using LLL.AutoCompute.Internal;
using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using LLL.AutoCompute.EFCore.Explorer.Internal.Models;
using LLL.AutoCompute.EFCore.Internal;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Explorer.Internal;

public static class AutoComputeExplorerHelper
{
    // Per computed of a model: two contexts may map the same entity with different expressions
    private static readonly ConditionalWeakTable<ComputedMember, Delegate> _compiledComputedsCache = [];
    private static readonly ConditionalWeakTable<ComputedMember, Delegate> _compiledConsistencyCheckersCache = [];

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new CustomClassToStringConverter() }
    };

    public static async Task<EntDetailsModel> MapEntityType(
        IEntityType entityType,
        DbContext dbContext,
        Func<MethodInfo, bool> methodFilter)
    {
        var mappedProperties = new List<EntPropertyModel>();
        foreach (var p in entityType.GetProperties())
            mappedProperties.Add(await MapProperty(p, dbContext));

        var mappedNavigations = new List<EntNavigationModel>();
        foreach (var n in entityType.GetNavigations().Cast<INavigationBase>().Concat(entityType.GetSkipNavigations()))
            mappedNavigations.Add(await MapNavigation(n, dbContext));

        var mappedMethods = new List<EntMethodModel>();
        foreach (var m in entityType.ClrType.GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            if (methodFilter(m))
                mappedMethods.Add(MapMethod(m));
        }

        return new EntDetailsModel
        {
            Name = entityType.Name,
            Properties = [.. mappedProperties],
            Navigations = [.. mappedNavigations],
            Methods = [.. mappedMethods.OrderBy(m => m.Name)],
            Observers = [.. await Task.WhenAll((entityType.GetComputedObservers() ?? [])
                .Select(o => MapObserver(o, entityType.Name)))]
        };
    }

    public static async Task<EntPropertyModel> MapProperty(
        IProperty property,
        DbContext dbContext)
    {
        var key = (property.DeclaringType as IEntityType)?.FindKey(property);
        var computed = property.GetComputedMember();

        return new EntPropertyModel
        {
            Name = property.Name,
            IsPrimaryKey = key?.IsPrimaryKey() ?? false,
            IsShadow = property.IsShadowProperty(),
            ClrType = StringifyType(property.ClrType),
            EnumItems = GetEnumItems(property.ClrType),
            Computed = computed is not null
                ? await MapComputed(computed, dbContext)
                : null
        };
    }

    public static async Task<EntNavigationModel> MapNavigation(
        INavigationBase navigation,
        DbContext dbContext)
    {
        var computed = navigation.GetComputedMember();
        var foreignKey = (navigation as INavigation)?.ForeignKey;

        return new EntNavigationModel
        {
            Name = navigation.Name,
            IsCollection = navigation.IsCollection,
            TargetEntity = navigation.TargetEntityType.Name,
            FilterKey = foreignKey?.Properties.First().Name,
            IsOwned = navigation.TargetEntityType.IsOwned(),
            Computed = computed is not null
                ? await MapComputed(computed, dbContext)
                : null
        };
    }

    public static EntMethodModel MapMethod(MethodInfo m)
    {
        return new EntMethodModel
        {
            Name = $"{m.Name}()",
            ClrType = StringifyType(m.ReturnType),
            EnumItems = GetEnumItems(m.ReturnType),
        };
    }

    public static Dictionary<string, EntEnumItemModel>? GetEnumItems(Type type)
    {
        var underlyingType = Nullable.GetUnderlyingType(type) ?? type;

        return underlyingType.IsEnum
            ? Enum.GetValues(underlyingType).OfType<Enum>().ToDictionary(v => v.ToString("D"), v => new EntEnumItemModel
            {
                Label = v.ToString()!,
                Value = v.ToString("D")
            })
            : null;
    }

    /// <summary>The methods shown when the application did not choose them.</summary>
    internal static Func<MethodInfo, bool> DefaultMethodFilter(DbContext dbContext)
    {
        var body = MemberBody(dbContext);
        return m => !m.IsSpecialName && m.GetParameters().Length == 0
            && (m.Name == nameof(ToString) ? m.DeclaringType != typeof(object) : body(m, m.ReflectedType!) is not null);
    }

    // The resolvers the model is built with also know the body of a member
    private static Func<MemberInfo, Type, LambdaExpression?> MemberBody(DbContext dbContext)
    {
        var extension = dbContext.GetService<IDbContextOptions>().FindExtension<ComputedOptionsExtension>();
        IExpressionResolver[] resolvers = [StaticMemberExpressionResolver.Instance, .. extension?.ExpressionResolvers ?? []];

        return (member, type) => resolvers.Select(r => r.Resolve(member, type)).FirstOrDefault(body => body is not null);
    }

    public static async Task<EntComputedModel> MapComputed(
        ComputedMember computed,
        DbContext dbContext)
    {
        var allEntitiesDependencies = computed.ChangesProvider.EntityContext
            .GetAllObservedMembers(propagationTargetFilter: ChangePropagationTarget.AllEntities)
            .OfType<EFCoreObservedMember>()
            .ToArray();
        var loadedEntitiesDependencies = computed.ChangesProvider.EntityContext
            .GetAllObservedMembers(propagationTargetFilter: ChangePropagationTarget.LoadedEntities)
            .OfType<EFCoreObservedMember>()
            .ToArray();

        return new EntComputedModel
        {
            Name = computed.ToDebugString(),
            Entity = computed.EntityType.Name,
            Member = computed.Property.Name,
            Expression = CSharpWriter.Write(computed.ChangesProvider.Expression),
            RawExpression = ExpressionText.Describe(
                computed.ChangesProvider.RawExpression,
                [.. dbContext.Model.GetAllComputedMembers()],
                MemberBody(dbContext)),
            Dependencies = computed.ObservedMembers
                .Select(MapObservedMember)
                .OrderBy(m => m.EntityName)
                .ThenBy(m => m.MemberName)
                .ToArray(),
            AllEntitiesDependencies = allEntitiesDependencies
                .Select(MapObservedMember)
                .OrderBy(m => m.EntityName)
                .ThenBy(m => m.MemberName)
                .ToArray(),
            LoadedEntitiesDependencies = loadedEntitiesDependencies
                .Select(MapObservedMember)
                .OrderBy(m => m.EntityName)
                .ThenBy(m => m.MemberName)
                .ToArray(),
        };
    }

    public static async Task<EntObserverModel> MapObserver(ComputedObserver computed, string entityName)
    {
        var allEntitiesDependencies = computed.ChangesProvider.EntityContext
            .GetAllObservedMembers(propagationTargetFilter: ChangePropagationTarget.AllEntities)
            .OfType<EFCoreObservedMember>()
            .ToArray();
        var loadedEntitiesDependencies = computed.ChangesProvider.EntityContext
            .GetAllObservedMembers(propagationTargetFilter: ChangePropagationTarget.LoadedEntities)
            .OfType<EFCoreObservedMember>()
            .ToArray();

        return new EntObserverModel
        {
            Name = computed.Name,
            Entity = entityName,
            Expression = CSharpWriter.Write(computed.ChangesProvider.Expression),
            Dependencies = computed.ObservedMembers
                .Select(MapObservedMember)
                .OrderBy(m => m.EntityName)
                .ThenBy(m => m.MemberName)
                .ToArray(),
            AllEntitiesDependencies = allEntitiesDependencies
                .Select(MapObservedMember)
                .OrderBy(m => m.EntityName)
                .ThenBy(m => m.MemberName)
                .ToArray(),
            LoadedEntitiesDependencies = loadedEntitiesDependencies
                .Select(MapObservedMember)
                .OrderBy(m => m.EntityName)
                .ThenBy(m => m.MemberName)
                .ToArray(),
        };
    }

    public static EntObservedMemberModel MapObservedMember(EFCoreObservedMember observedMember)
    {
        return new EntObservedMemberModel
        {
            EntityName = observedMember.Member.DeclaringType.ContainingEntityType.Name,
            MemberName = observedMember.Member.Name,
            IsNavigation = observedMember.Member is INavigationBase
        };
    }

    public static string StringifyType(Type type)
    {
        var nullableInnerType = Nullable.GetUnderlyingType(type);
        if (nullableInnerType is not null)
        {
            return $"Nullable<{StringifyType(nullableInnerType)}>";
        }

        return type.FullName!;
    }

    public static JsonElement SerializeValue(object? value)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, value?.GetType() ?? typeof(object), _jsonOptions);
        return JsonSerializer.Deserialize<JsonElement>(bytes);
    }

    /// <summary>Recomputes a member of one record in memory, after loading what it reads through relationships.</summary>
    internal static async Task<(bool Consistent, object? Computed, string? Error)> CheckInMemory(
        DbContext dbContext, object entity, ComputedMember computedMember, CancellationToken cancellationToken = default)
    {
        try
        {
            await computedMember.LoadDependenciesAsync(dbContext, [entity], cancellationToken);

            var compute = _compiledComputedsCache.GetValue(computedMember, c => CompileForMemory(c.ChangesProvider.Expression));

            // The comparison of two references reads their keys, which there are none when one is empty
            if (computedMember.Property is INavigation { IsCollection: false } reference)
            {
                var expected = compute.DynamicInvoke(dbContext, entity);
                var stored = dbContext.Entry(entity).Reference(reference.Name).CurrentValue;
                if (expected is null || stored is null)
                    return (expected == stored, null, null);
            }

            var isConsistent = _compiledConsistencyCheckersCache.GetValue(computedMember,
                c => CompileForMemory(c.GetIsMemberConsistentLambda(dbContext)));

            // A navigation has no single value to show
            var computed = computedMember.Property is IProperty ? compute.DynamicInvoke(dbContext, entity) : null;

            return (isConsistent.DynamicInvoke(dbContext, entity) is true, computed, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, null, ex.GetBaseException().Message);
        }
    }

    // Expressions read shadow properties with EF.Property, which only the database understands
    private static Delegate CompileForMemory(LambdaExpression lambda)
    {
        var context = Expression.Parameter(typeof(DbContext), "context");
        var body = new ReadFromEntry(context).Visit(lambda.Body);
        return Expression.Lambda(body, [context, .. lambda.Parameters]).Compile();
    }

    private static object? ReadMember(DbContext dbContext, object entity, string name)
        => dbContext.Entry(entity).Member(name).CurrentValue;

    private sealed class ReadFromEntry(ParameterExpression context) : ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node)
            => node.Method.DeclaringType == typeof(EF) && node.Method.Name == nameof(EF.Property)
                ? Expression.Convert(
                    Expression.Call(typeof(AutoComputeExplorerHelper), nameof(ReadMember), null,
                        context, Visit(node.Arguments[0]), node.Arguments[1]),
                    node.Type)
                : base.VisitMethodCall(node);
    }

    /// <summary>The record with this id, as written in a URL. Null when there is none, or its key is composite.</summary>
    internal static async Task<object?> FindAsync(
        DbContext dbContext, IEntityType entityType, string id, CancellationToken cancellationToken = default)
    {
        if (entityType.FindPrimaryKey()?.Properties is not [var key])
            return null;

        // Unlike Convert.ChangeType, this reads ids such as Guids
        var type = Nullable.GetUnderlyingType(key.ClrType) ?? key.ClrType;
        var typedId = System.ComponentModel.TypeDescriptor.GetConverter(type).ConvertFromInvariantString(id);
        return await dbContext.FindAsync(entityType.ClrType, [typedId], cancellationToken);
    }

    public static async Task<EntDataModel> EntityToModel(
        DbContext dbContext,
        object entity,
        HashSet<string>? include,
        Func<MethodInfo, bool> methodFilter)
    {
        var entry = dbContext.Entry(entity);
        var entityType = entry.Metadata;

        var keyPropertyEntry = entry.Properties
            .FirstOrDefault(p => p.Metadata.IsKey());

        var model = new EntDataModel
        {
            Id = keyPropertyEntry?.CurrentValue!
        };

        foreach (var propertyEntry in entry.Properties)
        {
            var property = propertyEntry.Metadata;

            if (include is null || include.Contains(property.Name) || property.IsPrimaryKey())
            {
                model.PropertyValues[property.Name] = SerializeValue(propertyEntry.CurrentValue);

                var computedMember = property.GetComputedMember();
                if (computedMember is not null)
                {
                    var check = await CheckInMemory(dbContext, entity, computedMember);
                    model.ComputedValues[property.Name] = SerializeValue(check.Error ?? check.Computed);
                    model.MembersConsistency[property.Name] = SerializeValue((object?)check.Error ?? check.Consistent);
                }
            }
        }

        foreach (var referenceEntry in entry.References)
        {
            if (include is not null && !include.Contains(referenceEntry.Metadata.Name))
                continue;

            if (!referenceEntry.IsLoaded)
                await referenceEntry.LoadAsync();

            var targetEntry = referenceEntry.TargetEntry;
            if (targetEntry is not null)
            {
                var targetKeyPropertyEntry = targetEntry.Properties
                    .FirstOrDefault(p => p.Metadata.IsKey());

                if (targetKeyPropertyEntry is not null)
                {
                    model.ReferenceValues[referenceEntry.Metadata.Name] = new EntityReferenceModel
                    {
                        Id = targetKeyPropertyEntry.CurrentValue!,
                        ToStringValue = TextOf(targetEntry.Metadata, targetEntry.Entity)
                    };
                }
            }
        }

        foreach (var collectionEntry in entry.Collections)
        {
            if (include is not null && !include.Contains(collectionEntry.Metadata.Name))
                continue;

            if (collectionEntry.Metadata.IsShadowProperty())
                continue;

            var count = await collectionEntry.Query().OfType<object>().CountAsync();

            model.ReferenceValues[collectionEntry.Metadata.Name] = new EntityReferenceModel
            {
                Count = count
            };
        }

        foreach (var navigation in entry.Navigations)
        {
            var computedMember = navigation.Metadata.GetComputedMember();
            if (computedMember is null || (include is not null && !include.Contains(navigation.Metadata.Name)))
                continue;

            var check = await CheckInMemory(dbContext, entity, computedMember);
            model.MembersConsistency[navigation.Metadata.Name] = SerializeValue((object?)check.Error ?? check.Consistent);
        }

        foreach (var method in entityType.ClrType.GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            if (include is not null && include.Contains($"{method.Name}()") && methodFilter(method))
            {
                try
                {
                    model.MethodValues[$"{method.Name}()"] = SerializeValue(method.Invoke(entity, null));
                }
                catch (Exception ex)
                {
                    model.MethodValues[$"{method.Name}()"] = SerializeValue($"Error: {ex.Message}");
                }
            }
        }

        return model;
    }

    /// <summary>
    /// What a record calls itself. Null when its type does not override ToString, as the default only names the type,
    /// which for a lazy loading proxy is not even the entity's.
    /// </summary>
    private static string? TextOf(IEntityType entityType, object entity) =>
        entityType.ClrType.GetMethod(nameof(ToString), Type.EmptyTypes)!.DeclaringType == typeof(object)
            ? null
            : entity.ToString();

    /// <summary>The records of a collection, to be filtered and sorted like any other list. Null when there is no such one.</summary>
    internal static async Task<IQueryable<object>?> Children(DbContext dbContext, string entityName, string id, string navigationName,
        CancellationToken cancellationToken)
    {
        var entityType = dbContext.Model.FindEntityType(entityName);
        var entity = entityType is null ? null : await FindAsync(dbContext, entityType, id, cancellationToken);
        if (entity is null)
            return null;

        var entry = dbContext.Entry(entity);
        var navigation = (INavigationBase?)entry.Metadata.FindNavigation(navigationName) ?? entry.Metadata.FindSkipNavigation(navigationName);
        return navigation is { IsCollection: true }
            ? (IQueryable<object>)entry.Navigation(navigation.Name).Query()
            : null;
    }

    /// <summary>The records of a query that are also in another one.</summary>
    internal static IQueryable<object> Within(IEntityType entityType, IQueryable<object> query, IQueryable<object> among)
        => (IQueryable<object>)typeof(AutoComputeExplorerHelper)
            .GetMethod(nameof(WithinInternal), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(entityType.ClrType)
            .Invoke(null, [query, among])!;

    private static IQueryable<T> WithinInternal<T>(IQueryable<T> query, IQueryable<T> among)
        where T : class
        => query.Where(e => among.Any(a => a == e));

    public static async Task<EntListModel> GetPaginatedList(
        DbContext dbContext,
        IEntityType entityType,
        IQueryable<object> query,
        string? pageToken,
        int pageSize,
        string? include,
        Dictionary<string, string> filters,
        string? search,
        string? sortBy,
        bool sortDescending,
        Func<MethodInfo, bool> methodFilter,
        Func<object, EntDataModel, Task>? enrich = null)
    {
        var method = typeof(AutoComputeExplorerHelper).GetMethod(nameof(GetPaginatedListInternal), BindingFlags.NonPublic | BindingFlags.Static)!;
        var genericMethod = method.MakeGenericMethod(entityType.ClrType);
        return await (Task<EntListModel>)genericMethod.Invoke(null, [dbContext, entityType, query, pageToken, pageSize, include, filters, search, sortBy, sortDescending, methodFilter, enrich])!;
    }

    private static MethodCallExpression PropertyOf(ParameterExpression entity, IReadOnlyProperty property) =>
        Expression.Call(typeof(EF), nameof(EF.Property), [property.ClrType], entity, Expression.Constant(property.Name));

    private static IQueryable<T> Order<T>(IQueryable<T> query, ParameterExpression entity, IReadOnlyProperty property, bool descending, bool then)
    {
        var method = (then ? nameof(Queryable.ThenBy) : nameof(Queryable.OrderBy)) + (descending ? "Descending" : "");
        var lambda = Expression.Lambda(PropertyOf(entity, property), entity);

        return query.Provider.CreateQuery<T>(Expression.Call(typeof(Queryable), method,
            [typeof(T), property.ClrType], query.Expression, Expression.Quote(lambda)));
    }

    private static async Task<EntListModel> GetPaginatedListInternal<T>(
        DbContext dbContext,
        IEntityType entityType,
        IQueryable<object> query,
        string? pageToken,
        int pageSize,
        string? include,
        Dictionary<string, string> filters,
        string? search,
        string? sortBy,
        bool sortDescending,
        Func<MethodInfo, bool> methodFilter,
        Func<object, EntDataModel, Task>? enrich)
        where T : class
    {
        // Tracked even where queries are not by default: related data is loaded into the listed records
        var typedQuery = query.OfType<T>().AsTracking();

        var parameter = Expression.Parameter(typeof(T), "x");

        if (!string.IsNullOrEmpty(search))
        {
            var containsMethod = typeof(string).GetMethod("Contains", [typeof(string)])!;
            Expression? searchExpression = null;

            foreach (var property in entityType.GetProperties().Where(p => p.ClrType == typeof(string)))
            {
                var propertyAccess = Expression.Call(null,
                    typeof(EF).GetMethod(nameof(EF.Property))!.MakeGenericMethod(typeof(string)),
                    parameter, Expression.Constant(property.Name));

                var containsCall = Expression.Call(propertyAccess, containsMethod, Expression.Constant(search));

                if (searchExpression == null)
                    searchExpression = containsCall;
                else
                    searchExpression = Expression.OrElse(searchExpression, containsCall);
            }

            // Typing an id finds that record too
            if (entityType.FindPrimaryKey()?.Properties is [var key] && key.ClrType != typeof(string))
            {
                var converter = System.ComponentModel.TypeDescriptor.GetConverter(key.ClrType);
                if (converter.CanConvertFrom(typeof(string)) && converter.IsValid(search))
                {
                    var keyEquals = Expression.Equal(
                        Expression.Call(typeof(EF), nameof(EF.Property), [key.ClrType], parameter, Expression.Constant(key.Name)),
                        Expression.Constant(converter.ConvertFromInvariantString(search), key.ClrType));

                    searchExpression = searchExpression == null ? keyEquals : Expression.OrElse(searchExpression, keyEquals);
                }
            }

            if (searchExpression != null)
            {
                var searchLambda = Expression.Lambda<Func<T, bool>>(searchExpression, parameter);
                typedQuery = typedQuery.Where(searchLambda);
            }
        }

        foreach (var filter in filters)
        {
            var filterKey = filter.Key;
            var op = "eq";
            if (filterKey.EndsWith("_contains")) { op = "contains"; filterKey = filterKey[..^9]; }
            else if (filterKey.EndsWith("_startswith")) { op = "startswith"; filterKey = filterKey[..^11]; }
            else if (filterKey.EndsWith("_endswith")) { op = "endswith"; filterKey = filterKey[..^9]; }
            else if (filterKey.EndsWith("_gte")) { op = "gte"; filterKey = filterKey[..^4]; }
            else if (filterKey.EndsWith("_lte")) { op = "lte"; filterKey = filterKey[..^4]; }
            else if (filterKey.EndsWith("_gt")) { op = "gt"; filterKey = filterKey[..^3]; }
            else if (filterKey.EndsWith("_lt")) { op = "lt"; filterKey = filterKey[..^3]; }

            var property = entityType.FindProperty(filterKey);
            var navigation = entityType.FindNavigation(filterKey);
            if (property == null && navigation == null) continue;

            var filterValue = filter.Value;
            if (string.IsNullOrEmpty(filterValue)) continue;

            var targetProperty = property;

            if (navigation != null)
                targetProperty = navigation.ForeignKey.Properties.FirstOrDefault();

            if (targetProperty == null) continue;

            var propertyType = targetProperty.ClrType;
            var genericEfPropertyMethod = typeof(EF).GetMethods()
                .Single(m => m.Name == nameof(EF.Property) && m.IsGenericMethod && m.GetParameters().Length == 2)
                .MakeGenericMethod(propertyType);
            var propertyAccess = Expression.Call(null, genericEfPropertyMethod, parameter, Expression.Constant(targetProperty.Name));

            Expression? comparison = null;
            var textMethod = op switch
            {
                "contains" => nameof(string.Contains),
                "startswith" => nameof(string.StartsWith),
                "endswith" => nameof(string.EndsWith),
                _ => null
            };

            if (textMethod is not null && propertyType == typeof(string))
            {
                var method = typeof(string).GetMethod(textMethod, [typeof(string)])!;
                comparison = Expression.Call(propertyAccess, method, Expression.Constant(filterValue));
            }
            else
            {
                try
                {
                    var targetType = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
                    object convertedValue;

                    if (targetType == typeof(DateOnly))
                    {
                        var datePart = filterValue.Contains('T') ? filterValue.Split('T')[0] : filterValue;
                        convertedValue = DateOnly.Parse(datePart);
                    }
                    else if (targetType == typeof(Guid))
                    {
                        convertedValue = Guid.Parse(filterValue);
                    }
                    else if (targetType == typeof(DateTime) && filterValue.Contains('T'))
                    {
                        convertedValue = DateTime.Parse(filterValue, null, System.Globalization.DateTimeStyles.RoundtripKind);
                    }
                    else if (targetType.IsEnum)
                    {
                        convertedValue = Enum.Parse(targetType, filterValue);
                    }
                    else
                    {
                        convertedValue = Convert.ChangeType(filterValue, targetType);
                    }

                    var constant = Expression.Constant(convertedValue, propertyType);

                    comparison = op switch
                    {
                        "gte" => Expression.GreaterThanOrEqual(propertyAccess, constant),
                        "lte" => Expression.LessThanOrEqual(propertyAccess, constant),
                        "gt" => Expression.GreaterThan(propertyAccess, constant),
                        "lt" => Expression.LessThan(propertyAccess, constant),
                        _ => Expression.Equal(propertyAccess, constant)
                    };
                }
                catch { /* Ignore invalid formats */ }
            }

            if (comparison != null)
            {
                var filterLambda = Expression.Lambda<Func<T, bool>>(comparison, parameter);
                typedQuery = typedQuery.Where(filterLambda);
            }
        }

        var keys = entityType.FindPrimaryKey()!.Properties;
        var sortProperty = string.IsNullOrEmpty(sortBy) ? null : entityType.FindProperty(sortBy);

        // In the order of a numeric key, the last key of a page says where the next one starts.
        // In any other order it says nothing about what was already shown, so the rows are counted instead
        var byKey = keys is [var only] && (sortProperty is null || sortProperty == only)
            && (only.ClrType == typeof(int) || only.ClrType == typeof(long) || only.ClrType == typeof(short));
        var offset = 0;
        IQueryable<T> orderedQuery;

        if (byKey)
        {
            if (!string.IsNullOrEmpty(pageToken))
            {
                var lastKey = Expression.Constant(Convert.ChangeType(pageToken, keys[0].ClrType), keys[0].ClrType);
                var property = PropertyOf(parameter, keys[0]);
                var after = sortDescending ? Expression.LessThan(property, lastKey) : Expression.GreaterThan(property, lastKey);
                typedQuery = typedQuery.Where(Expression.Lambda<Func<T, bool>>(after, parameter));
            }
            orderedQuery = Order(typedQuery, parameter, keys[0], sortDescending, then: false);
        }
        else
        {
            offset = string.IsNullOrEmpty(pageToken) ? 0 : int.Parse(pageToken);
            orderedQuery = sortProperty is null ? typedQuery : Order(typedQuery, parameter, sortProperty, sortDescending, then: false);
            // Rows with the same value need a fixed order among themselves, or a page could repeat them
            for (var i = 0; i < keys.Count; i++)
                orderedQuery = Order(orderedQuery, parameter, keys[i], descending: false, then: i > 0 || sortProperty is not null);
            orderedQuery = orderedQuery.Skip(offset);
        }

        var items = await orderedQuery.Take(pageSize + 1).ToListAsync();

        var hasNextPage = items.Count > pageSize;
        if (hasNextPage)
            items.RemoveAt(items.Count - 1);

        var parsedInclude = include?.Split(",").ToHashSet();

        var entitiesModels = new List<EntDataModel>();
        foreach (var e in items)
        {
            var model = await EntityToModel(dbContext, e, parsedInclude, methodFilter);
            if (enrich is not null)
                await enrich(e, model);
            entitiesModels.Add(model);
        }

        string? nextPageToken = null;
        if (hasNextPage)
        {
            nextPageToken = byKey
                ? dbContext.Entry(items[^1]).Property(keys[0].Name).CurrentValue?.ToString()
                : (offset + pageSize).ToString();
        }

        return new EntListModel
        {
            Entities = entitiesModels.ToArray(),
            NextPageToken = nextPageToken,
            HasNextPage = hasNextPage
        };
    }
}

public class CustomClassToStringConverter : JsonConverter<object>
{
    public override bool CanConvert(Type typeToConvert)
    {
        // Unwrap nullable
        typeToConvert = Nullable.GetUnderlyingType(typeToConvert) ?? typeToConvert;

        // Exclude primitives
        if (typeToConvert.IsPrimitive ||
            typeToConvert.IsEnum ||
            typeToConvert == typeof(string) ||
            typeToConvert == typeof(decimal) ||
            typeToConvert == typeof(DateTime) ||
            typeToConvert == typeof(DateTimeOffset) ||
            typeToConvert == typeof(DateOnly) ||
            typeToConvert == typeof(TimeOnly) ||
            typeToConvert == typeof(Guid) ||
            typeToConvert == typeof(JsonElement))
            return false;

        // Exclude arrays and collections
        if (typeof(IEnumerable).IsAssignableFrom(typeToConvert))
            return false;

        // Exclude dictionaries
        if (typeof(IDictionary).IsAssignableFrom(typeToConvert))
            return false;

        // Only apply to custom reference types
        return typeToConvert.IsClass;
    }

    public override object? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        throw new NotSupportedException();
    }

    public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
    {
        if (value == null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStringValue(value.ToString());
    }
}
