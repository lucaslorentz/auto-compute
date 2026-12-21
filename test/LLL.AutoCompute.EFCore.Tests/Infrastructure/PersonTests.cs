using System.Linq.Expressions;
using LLL.AutoCompute.ChangesProviders;
using Microsoft.EntityFrameworkCore;

namespace LLL.AutoCompute.EFCore.Tests;

/// <summary>Tests over a seeded <see cref="PersonDbContext"/>, new for each test.</summary>
public abstract class PersonTests(PersonDbContextParams? parameters = null, bool useLazyLoadingProxies = true) : IAsyncLifetime
{
    protected PersonDbContext Context { get; private set; } = default!;

    public Task InitializeAsync() => UseNewContext(useLazyLoadingProxies);

    public async Task DisposeAsync() => await Context.DisposeAsync();

    /// <summary>Replaces the context, and its database, for a test that needs a different setup.</summary>
    protected async Task UseNewContext(bool useLazyLoadingProxies = true, Func<PersonDbContext, Task>? seedData = null)
    {
        if (Context is not null)
            await Context.DisposeAsync();

        Context = await TestDbContextFactory.Create(
            options => new PersonDbContext(options, parameters ?? new PersonDbContextParams()),
            seedData is null ? null : context => seedData((PersonDbContext)context),
            useLazyLoadingProxies);
    }

    protected Task<IReadOnlyDictionary<TEntity, TChange>> GetChanges<TEntity, TValue, TChange>(
        Expression<Func<TEntity, TValue>> computedExpression,
        ChangeCalculatorSelector<TValue, TChange> calculator) where TEntity : class
        => Context.GetChangesAsync(computedExpression, null, calculator);

    /// <summary>A provider reports, on each call, what changed since the previous one.</summary>
    protected EFCoreChangesProvider<TEntity, TChange> GetChangesProvider<TEntity, TValue, TChange>(
        Expression<Func<TEntity, TValue>> computedExpression,
        ChangeCalculatorSelector<TValue, TChange> calculator) where TEntity : class
        => Context.GetChangesProvider(computedExpression, null, calculator);

    protected Task Load(object entity, string navigation) => Context.Entry(entity).Navigation(navigation).LoadAsync();

    protected bool IsLoaded(object entity, string navigation) => Context.Entry(entity).Navigation(navigation).IsLoaded;
}
