using System.Linq.Expressions;
using AwesomeAssertions;
using LLL.AutoCompute.ChangeCalculators;
using LLL.AutoCompute.ChangesProviders;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests;

public static class ChangeAssertions
{
    /// <summary>Gets the changes of a computed expression and asserts that they are exactly the given (entity, change) pairs.</summary>
    public static async Task ShouldHaveChanges<TEntity, TValue, TChange>(
        this DbContext context,
        Expression<Func<TEntity, TValue>> computedExpression,
        ChangeCalculatorSelector<TValue, TChange> calculationSelector,
        params (TEntity Entity, TChange Change)[] expected) where TEntity : class
    {
        var changes = await context.GetChangesAsync(computedExpression, null, calculationSelector);
        changes.Should().BeEquivalentTo(expected.ToDictionary(e => e.Entity, e => e.Change));
    }

    /// <summary>Gets the pending changes of a provider and asserts that they are exactly the given (entity, change) pairs.</summary>
    public static async Task ShouldHaveChanges<TEntity, TChange>(
        this EFCoreChangesProvider<TEntity, TChange> provider,
        params (TEntity Entity, TChange Change)[] expected) where TEntity : class
    {
        var changes = await provider.GetChangesAsync();
        changes.Should().BeEquivalentTo(expected.ToDictionary(e => e.Entity, e => e.Change));
    }

    public static async Task ShouldHaveNoChanges<TEntity, TChange>(this EFCoreChangesProvider<TEntity, TChange> provider)
        where TEntity : class
    {
        var changes = await provider.GetChangesAsync();
        changes.Should().BeEmpty();
    }
}
