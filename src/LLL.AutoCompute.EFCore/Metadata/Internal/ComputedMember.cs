using System.Collections;
using System.Collections.Frozen;
using System.Linq.Expressions;
using System.Reflection;
using LLL.AutoCompute.EFCore.Internal;
using LLL.AutoCompute.Internal.ExpressionVisitors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Metadata.Internal;

public abstract class ComputedMember(
    IComputedChangesProvider changesProvider)
    : ComputedBase(changesProvider)
{
    public IEntityType EntityType => Property.DeclaringType.ContainingEntityType;
    public abstract IPropertyBase Property { get; }
    public abstract Task<ComputedMemberConsistency> CheckConsistencyAsync(DbContext dbContext, DateTime since, CancellationToken cancellationToken = default);
    public abstract IQueryable QueryInconsistentEntities(DbContext dbContext, DateTime since);
    public abstract LambdaExpression GetIsMemberInconsistentLambda(DbContext dbContext);
    public abstract LambdaExpression GetIsMemberConsistentLambda(DbContext dbContext);
    public abstract Task FixAsync(object entity, DbContext dbContext, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks one page of entities, ordered by primary key, starting after <paramref name="pageToken"/>
    /// (null for the first page). Call again with <see cref="ConsistencyCheckPage.NextPageToken"/> until it is null.
    /// Keys the database cannot compare, such as converted values, are processed in one page, whatever its size.
    /// </summary>
    public abstract Task<ConsistencyCheckPage> CheckPageAsync(
        DbContext dbContext, DateTime since, string? pageToken, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fixes and saves one page of inconsistent entities.
    /// Uses the context as scratch space and clears its change tracker, so pass a dedicated DbContext.
    /// Keys the database cannot compare are processed in one page, as in <see cref="CheckPageAsync"/>.
    /// </summary>
    public abstract Task<ConsistencyFixPage> FixPageAsync(
        DbContext dbContext, DateTime since, string? pageToken, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the related data the expression reads, so that it can be evaluated in memory. <see cref="FixAsync"/> does
    /// it for its entity: call this beforehand to load for many entities at once.
    /// </summary>
    public async Task LoadDependenciesAsync(DbContext dbContext, IReadOnlyCollection<object> entities,
        CancellationToken cancellationToken = default)
    {
        var input = new ComputedInput()
            .Set(dbContext)
            .Set(new EFCoreChangeset())
            .Set(cancellationToken);

        await ChangesProvider.EntityContext.PreLoadNavigationsAsync(input, entities);
    }

    public override string ToDebugString()
    {
        return $"{Property.DeclaringType.Name}.{Property.Name}";
    }

    public abstract Task<EFCoreChangeset> Update(ComputedInput input);

    protected static void MaybeUpdateProperty(PropertyEntry propertyEntry, object? newValue, EFCoreChangeset? updateChanges)
    {
        var valueComparer = propertyEntry.Metadata.GetValueComparer();
        if (valueComparer.Equals(propertyEntry.CurrentValue, newValue))
            return;

        updateChanges?.RegisterPropertyChange(propertyEntry.Metadata, propertyEntry.EntityEntry.Entity, propertyEntry.CurrentValue, newValue);

        propertyEntry.CurrentValue = newValue;
    }

    protected static async Task MaybeUpdateNavigation(
        NavigationEntry navigationEntry,
        object? newValue,
        EFCoreChangeset? updateChanges,
        IReadOnlySet<IPropertyBase> updateMembers,
        Delegate? reuseKeySelector,
        CancellationToken cancellationToken)
    {
        var navigation = navigationEntry.Metadata;
        var dbContext = navigationEntry.EntityEntry.Context;
        var entity = navigationEntry.EntityEntry.Entity;
        var itemsToRemove = navigationEntry.GetOriginalEntities().ToHashSet();
        var itemsToAdd = new HashSet<object>();
        var newItems = navigation.IsCollection
            ? (newValue is IEnumerable enumerable ? enumerable : Array.Empty<object>())
            : (newValue is not null ? [newValue] : Array.Empty<object>());

        foreach (var newItem in newItems)
        {
            var existingItem = reuseKeySelector is not null
                ? FindEntityToReuse(itemsToRemove, newItem, reuseKeySelector)
                : null;

            if (existingItem is null)
            {
                if (dbContext.Entry(newItem).State == EntityState.Detached)
                    dbContext.Add(newItem);

                itemsToAdd.Add(newItem);

                if (updateChanges is not null)
                {
                    var entry = dbContext.Entry(newItem);
                    foreach (var member in updateMembers)
                    {
                        var observedMember = member.GetObservedMember();
                        if (observedMember is not null)
                            await observedMember.CollectChangesAsync(entry, updateChanges, cancellationToken);
                    }
                }
            }
            else
            {
                itemsToRemove.Remove(existingItem);

                foreach (var memberToUpdate in updateMembers)
                {
                    var existingEntityEntry = dbContext.Entry(existingItem);
                    var existingMemberEntry = existingEntityEntry.Member(memberToUpdate);
                    var newMemberValue = memberToUpdate.GetGetter().GetClrValueUsingContainingEntity(newItem);
                    switch (existingMemberEntry)
                    {
                        case PropertyEntry existingPropertyEntry:
                            MaybeUpdateProperty(
                                existingPropertyEntry,
                                newMemberValue,
                                updateChanges);
                            break;
                        case NavigationEntry existingNavigationEntry:
                            await MaybeUpdateNavigation(
                                existingNavigationEntry,
                                newMemberValue,
                                updateChanges,
                                FrozenSet<IPropertyBase>.Empty,
                                null,
                                cancellationToken);
                            break;
                        default:
                            throw new NotSupportedException($"Controlled member {memberToUpdate} is not supported");
                    }
                }
            }
        }

        var collectionAccessor = navigation.GetCollectionAccessor();
        foreach (var entityToRemove in itemsToRemove)
        {
            if (collectionAccessor is not null)
                collectionAccessor.Remove(entity, entityToRemove);
            else
                navigationEntry.CurrentValue = null;

            if (updateChanges is not null)
            {
                updateChanges.RegisterNavigationRemoved(navigation, entity, entityToRemove);

                if (navigation.Inverse is not null)
                    updateChanges.RegisterNavigationRemoved(navigation.Inverse, entityToRemove, entity);

                var observedEntityType = navigation.TargetEntityType.GetObservedEntityType();
                if (observedEntityType is not null)
                {
                    var entry = dbContext.Entry(entityToRemove);
                    await observedEntityType.CollectChangesAsync(entry, updateChanges, cancellationToken);
                }
            }
        }

        foreach (var entityToAdd in itemsToAdd)
        {
            if (collectionAccessor is not null)
                collectionAccessor.Add(entity, entityToAdd, false);
            else
                navigationEntry.CurrentValue = entityToAdd;

            if (updateChanges is not null)
            {
                updateChanges.RegisterNavigationAdded(navigation, entity, entityToAdd);

                if (navigation.Inverse is not null)
                    updateChanges.RegisterNavigationAdded(navigation.Inverse, entityToAdd, entity);

                var observedEntityType = navigation.TargetEntityType.GetObservedEntityType();
                if (observedEntityType is not null)
                {
                    var entry = dbContext.Entry(entityToAdd);
                    await observedEntityType.CollectChangesAsync(entry, updateChanges, cancellationToken);
                }
            }
        }
    }

    private static object? FindEntityToReuse(
        IEnumerable<object> availableEntities,
        object newEntity,
        Delegate reuseKeySelector)
    {
        if (reuseKeySelector is null)
            return null;

        var reuseKey = reuseKeySelector.DynamicInvoke(newEntity);
        return availableEntities.FirstOrDefault(x => Equals(reuseKeySelector.DynamicInvoke(x), reuseKey));
    }
}

public abstract class ComputedMember<TEntity, TMember>(
    IComputedChangesProvider changesProvider)
    : ComputedMember(changesProvider)
    where TEntity : class
{
    public override async Task<ComputedMemberConsistency> CheckConsistencyAsync(DbContext dbContext, DateTime since, CancellationToken cancellationToken = default)
    {
        var data = await dbContext.CreateConsistencyQuery<TEntity>(EntityType, since)
            .GroupBy(GetIsMemberConsistentLambda(dbContext))
            .Select(x => new
            {
                IsConsistent = x.Key,
                Count = x.Count()
            })
            .ToArrayAsync(cancellationToken);

        var result = data.ToDictionary(x => x.IsConsistent, x => x.Count);

        if (!result.TryGetValue(false, out var inconsistent))
            inconsistent = 0;

        if (!result.TryGetValue(true, out var consistent))
            consistent = 0;

        return new ComputedMemberConsistency(consistent, inconsistent);
    }

    public override async Task<ConsistencyCheckPage> CheckPageAsync(
        DbContext dbContext, DateTime since, string? pageToken, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var key = GetPrimaryKey();
        var query = dbContext.CreateConsistencyQuery<TEntity>(EntityType, since);
        var isConsistent = (Expression<Func<TEntity, bool>>)GetIsMemberConsistentLambda(dbContext);

        if (!KeysetPagination.Supports(key))
        {
            var groups = await query
                .GroupBy(isConsistent)
                .Select(x => new { IsConsistent = x.Key, Count = x.Count() })
                .ToArrayAsync(cancellationToken);

            return new ConsistencyCheckPage(groups.Sum(x => x.Count), groups.Where(x => !x.IsConsistent).Sum(x => x.Count), null);
        }

        // Read once, so that what was checked and where the next page starts cannot disagree.
        // Keys are read as values: entities that are not tracked have no shadow keys to tell
        var entity = isConsistent.Parameters[0];
        var columns = key.Properties
            .Select(p => KeysetPagination.Column(entity, p))
            .Append(isConsistent.Body)
            .Select(c => Expression.Convert(c, typeof(object)));
        var rows = await KeysetPagination.Apply(query, key, pageToken)
            .Take(pageSize)
            .Select(Expression.Lambda<Func<TEntity, object?[]>>(Expression.NewArrayInit(typeof(object), columns), entity))
            .ToArrayAsync(cancellationToken);

        var nextPageToken = rows.Length == pageSize ? KeysetPagination.Encode(key, rows[^1][..^1]) : null;

        return new ConsistencyCheckPage(rows.Length, rows.Count(r => !(bool)r[^1]!), nextPageToken);
    }

    public override async Task<ConsistencyFixPage> FixPageAsync(
        DbContext dbContext, DateTime since, string? pageToken, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var key = GetPrimaryKey();
        var query = dbContext.CreateConsistencyQuery<TEntity>(EntityType, since)
            .Where(GetIsMemberInconsistentLambda(dbContext));

        var paged = KeysetPagination.Supports(key);
        // Tracked even where queries are not by default, or there would be nothing to save
        var entities = await (paged ? KeysetPagination.Apply(query, key, pageToken).Take(pageSize) : query).AsTracking().ToListAsync(cancellationToken);
        await LoadDependenciesAsync(dbContext, entities, cancellationToken);

        foreach (var entity in entities)
            await FixAsync(entity, dbContext, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        var nextPageToken = paged && entities.Count >= pageSize ? KeysetPagination.Encode(dbContext, key, entities[^1]) : null;

        dbContext.ChangeTracker.Clear();

        return new ConsistencyFixPage(entities.Count, nextPageToken);
    }

    private IKey GetPrimaryKey()
    {
        return EntityType.FindPrimaryKey()
            ?? throw new InvalidOperationException($"{EntityType.Name} has no primary key, paged consistency needs one");
    }

    public override IQueryable<TEntity> QueryInconsistentEntities(DbContext dbContext, DateTime since)
    {
        return dbContext.CreateConsistencyQuery<TEntity>(EntityType, since)
            .Where(GetIsMemberInconsistentLambda(dbContext));
    }

    public override Expression<Func<TEntity, bool>> GetIsMemberInconsistentLambda(DbContext dbContext)
    {
        var isMemberConsistentLambda = GetIsMemberConsistentLambda(dbContext);
        return (Expression<Func<TEntity, bool>>)Expression.Lambda(
            Expression.Not(isMemberConsistentLambda.Body),
            isMemberConsistentLambda.Parameters
        );
    }

    public override Expression<Func<TEntity, bool>> GetIsMemberConsistentLambda(DbContext dbContext)
    {
        var consistencyCheck = Property.GetConsistencyCheck();
        if (consistencyCheck is null)
        {
            var entParameter = ChangesProvider.Expression.Parameters.First();

            var computedValue = new RemoveChangeComputedTrackingVisitor().Visit(
                ChangesProvider.Expression.Body
            );

            var storedValue = CreateEFPropertyExpression(entParameter, Property);

            consistencyCheck = Expression.Lambda<Func<TEntity, bool>>(
                CreateIsValueConsistentExpression(computedValue, storedValue),
                entParameter
            );
        }

        return dbContext.PrepareComputedExpression<Expression<Func<TEntity, bool>>>(consistencyCheck);
    }

    protected abstract Expression CreateIsValueConsistentExpression(Expression computedValue, Expression storedValue);

    private static readonly MethodInfo _efPropertyMethod = ((Func<object, string, object>)EF.Property<object>)
        .Method.GetGenericMethodDefinition();

    protected static Expression CreateEFPropertyExpression(
        Expression expression,
        IPropertyBase property)
    {
        if (property.PropertyInfo is not null)
        {
            return Expression.Property(
                expression,
                property.PropertyInfo
            );
        }
        else if (property.FieldInfo is not null)
        {
            return Expression.Field(
                expression,
                property.FieldInfo
            );
        }
        else if (property.IsShadowProperty())
        {
            return Expression.Call(
                null,
                _efPropertyMethod.MakeGenericMethod(property.ClrType),
                expression,
                Expression.Constant(property.Name)
            );
        }
        else
        {
            throw new Exception("Unsupported property access");
        }
    }
}
