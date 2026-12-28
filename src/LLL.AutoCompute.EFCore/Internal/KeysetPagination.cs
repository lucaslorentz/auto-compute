using System.Linq.Expressions;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Internal;

/// <summary>
/// Keyset (cursor) pagination over an entity's primary key, simple or composite.
/// The page token is the key of the last row of the previous page, encoded as opaque base64url JSON.
/// The "greater than" condition is expanded as <c>(a &gt; A) OR (a = A AND b &gt; B) ...</c>
/// because EF Core does not translate tuple comparisons.
/// See <see href="https://learn.microsoft.com/ef/core/querying/pagination#keyset-pagination"/>.
/// </summary>
internal static class KeysetPagination
{
    private static readonly System.Reflection.MethodInfo _orderBy = typeof(Queryable).GetMethods()
        .Single(m => m.Name == nameof(Queryable.OrderBy) && m.GetParameters().Length == 2);

    private static readonly System.Reflection.MethodInfo _thenBy = typeof(Queryable).GetMethods()
        .Single(m => m.Name == nameof(Queryable.ThenBy) && m.GetParameters().Length == 2);

    /// <summary>
    /// Whether "greater than" on the key can be translated to the database. Not so for converted values, whose
    /// stored order and operators are unknown: those are processed in a single page.
    /// </summary>
    public static bool Supports(IKey key)
        => key.Properties.All(p => p.GetValueConverter() is null && p.GetProviderClrType() is null
            && typeof(IComparable).IsAssignableFrom(Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType));

    public static IQueryable<TEntity> Apply<TEntity>(
        IQueryable<TEntity> query,
        IKey key,
        string? pageToken)
        where TEntity : class
    {
        if (pageToken is not null)
        {
            var values = Decode(key, pageToken);
            query = query.Where(CreateAfterPredicate<TEntity>(key, values));
        }

        return OrderByKey(query, key);
    }

    private static IOrderedQueryable<TEntity> OrderByKey<TEntity>(IQueryable<TEntity> query, IKey key)
        where TEntity : class
    {
        IOrderedQueryable<TEntity>? ordered = null;
        foreach (var property in key.Properties)
        {
            var selector = KeySelector<TEntity>(property);
            var method = ordered is null
                ? _orderBy.MakeGenericMethod(typeof(TEntity), property.ClrType)
                : _thenBy.MakeGenericMethod(typeof(TEntity), property.ClrType);
            ordered = (IOrderedQueryable<TEntity>)method.Invoke(null, [ordered ?? query, selector])!;
        }

        return ordered!;
    }

    // Read through the change tracker, so keys that only exist in the model work too
    private static object?[] Values(DbContext dbContext, IKey key, object entity)
        => key.Properties.Select(p => dbContext.Entry(entity).Property(p.Name).CurrentValue).ToArray();

    public static string Encode(DbContext dbContext, IKey key, object entity)
        => Encode(key, Values(dbContext, key, entity));

    public static string Encode(IKey key, object?[] values)
    {
        var json = JsonSerializer.Serialize(
            key.Properties.Select((p, i) => JsonSerializer.SerializeToElement(values[i], p.ClrType)).ToArray());
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    public static object?[] Decode(IKey key, string pageToken)
    {
        var padded = pageToken.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        var elements = JsonSerializer.Deserialize<JsonElement[]>(Convert.FromBase64String(padded))
            ?? throw new ArgumentException("Invalid page token");

        if (elements.Length != key.Properties.Count)
            throw new ArgumentException("Page token does not match the entity key");

        return key.Properties
            .Select((p, i) => elements[i].Deserialize(p.ClrType))
            .ToArray();
    }

    private static Expression<Func<TEntity, bool>> CreateAfterPredicate<TEntity>(IKey key, object?[] values)
    {
        var entity = Expression.Parameter(typeof(TEntity), "e");
        Expression? result = null;

        for (var i = 0; i < key.Properties.Count; i++)
        {
            Expression term = Greater(Column(entity, key.Properties[i]), Parameter(key.Properties[i], values[i]));

            for (var j = i - 1; j >= 0; j--)
            {
                term = Expression.AndAlso(
                    Expression.Equal(Column(entity, key.Properties[j]), Parameter(key.Properties[j], values[j])),
                    term);
            }

            result = result is null ? term : Expression.OrElse(result, term);
        }

        return Expression.Lambda<Func<TEntity, bool>>(result!, entity);
    }

    public static Expression Column(Expression entity, IProperty property)
    {
        return Expression.Call(
            typeof(EF), nameof(EF.Property), [property.ClrType], entity, Expression.Constant(property.Name));
    }

    // Boxed so EF parameterizes the value instead of inlining it as a constant (keeps query plans reusable)
    private static Expression Parameter(IProperty property, object? value)
    {
        var boxType = typeof(Box<>).MakeGenericType(property.ClrType);
        var box = Activator.CreateInstance(boxType, value)!;
        return Expression.Field(Expression.Constant(box), nameof(Box<int>.Value));
    }

    private static Expression Greater(Expression left, Expression right)
    {
        if (left.Type.IsEnum)
        {
            var number = Enum.GetUnderlyingType(left.Type);
            return Greater(Expression.Convert(left, number), Expression.Convert(right, number));
        }

        if (left.Type == typeof(string))
        {
            return Expression.GreaterThan(
                Expression.Call(typeof(string), nameof(string.Compare), null, left, right),
                Expression.Constant(0));
        }

        try
        {
            return Expression.GreaterThan(left, right);
        }
        catch (InvalidOperationException)
        {
            // no > operator (Guid, ...): fall back to CompareTo
            return Expression.GreaterThan(
                Expression.Call(left, left.Type.GetMethod(nameof(IComparable.CompareTo), [left.Type])!, right),
                Expression.Constant(0));
        }
    }

    private static LambdaExpression KeySelector<TEntity>(IProperty property)
    {
        var entity = Expression.Parameter(typeof(TEntity), "e");
        return Expression.Lambda(Column(entity, property), entity);
    }

    private sealed class Box<T>(T value)
    {
        public T Value = value;
    }
}
