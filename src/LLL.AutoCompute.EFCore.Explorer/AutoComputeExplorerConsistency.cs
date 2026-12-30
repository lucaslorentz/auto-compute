using LLL.AutoCompute.EFCore.Explorer.Internal;
using System.Linq.Expressions;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;

namespace LLL.AutoCompute.EFCore.Explorer;

/// <summary>Which records, and which of their computeds, are wrong.</summary>
internal static class AutoComputeExplorerConsistency
{
    /// <summary>Stands for every computed of the entity, where one member is expected.</summary>
    public const string AnyMember = "*";

    /// <summary>
    /// The records where a computed, or any of them, is wrong, from a date on. Null when there is no such computed.
    /// </summary>
    public static IQueryable<object>? Inconsistent(DbContext dbContext, IEntityType entityType, string member,
        DateTime since)
    {
        var computeds = dbContext.Model.GetAllComputedMembers()
            .Where(c => c.EntityType.IsAssignableFrom(entityType) && (member == AnyMember || c.Property.Name == member))
            .ToArray();
        if (computeds.Length == 0)
            return null;

        var among = (IQueryable<object>)typeof(DbContextExtensions)
            .GetMethods()
            .Single(m => m.Name == nameof(DbContextExtensions.CreateConsistencyQuery))
            .MakeGenericMethod(entityType.ClrType)
            .Invoke(null, [dbContext, entityType, since])!;

        // One condition: wrong in the first, or in the second, and so on
        var record = Expression.Parameter(entityType.ClrType, "e");
        var wrong = computeds
            .Select(c => c.GetIsMemberInconsistentLambda(dbContext))
            .Select(l => ReplacingExpressionVisitor.Replace(l.Parameters[0], record, l.Body))
            .Aggregate(Expression.OrElse);
        var where = Expression.Call(typeof(Queryable), nameof(Queryable.Where), [entityType.ClrType],
            among.Expression, Expression.Quote(Expression.Lambda(wrong, record)));

        return (IQueryable<object>)among.Provider.CreateQuery(where);
    }

    // No start date means everything. A date every supported database can hold
    private static readonly DateTime Beginning = new(1900, 1, 1);

    /// <summary>
    /// The date records are checked from, in the form the entity's columns take: some databases refuse a UTC date for a
    /// column without a time zone, and the other way round.
    /// </summary>
    public static DateTime ConsistencySince(IReadOnlyEntityType entityType, DateTime? since)
    {
        var zoned = entityType.GetProperties()
            .Where(p => (Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType) == typeof(DateTime))
            .Select(p => p.GetColumnType())
            .OfType<string>()
            .Any(t => t.Contains("with time zone", StringComparison.OrdinalIgnoreCase) || t.StartsWith("timestamptz", StringComparison.OrdinalIgnoreCase));

        var date = since ?? Beginning;
        if (zoned && date.Kind == DateTimeKind.Local)
            date = date.ToUniversalTime();

        return DateTime.SpecifyKind(date, zoned ? DateTimeKind.Utc : DateTimeKind.Unspecified);
    }

    /// <summary>Recomputes every computed of one record.</summary>
    public static async Task<IReadOnlyList<(ComputedMember Computed, bool Consistent, object? Value, string? Error)>> Check(
        DbContext dbContext, object entity, CancellationToken cancellationToken)
    {
        var entityType = dbContext.Entry(entity).Metadata;
        var results = new List<(ComputedMember, bool, object?, string?)>();
        foreach (var computed in dbContext.Model.GetAllComputedMembers().Where(c => c.EntityType.IsAssignableFrom(entityType)))
        {
            var (consistent, value, error) = await AutoComputeExplorerHelper.CheckInMemory(dbContext, entity, computed, cancellationToken);
            results.Add((computed, consistent, value, error));
        }

        return results;
    }

    /// <summary>Says which computeds of a listed record are wrong.</summary>
    public static async Task Mark(DbContext dbContext, object entity, Internal.Models.EntDataModel model, CancellationToken cancellationToken)
    {
        var checks = await Check(dbContext, entity, cancellationToken);
        model.Wrong = checks.Where(c => c.Error is null && !c.Consistent).Select(c => c.Computed.Property.Name).ToArray();
        model.Failed = checks.Count(c => c.Error is not null);
    }
}
