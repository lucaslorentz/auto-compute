using System.Collections;
using Castle.DynamicProxy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Proxies.Internal;

/// <summary>
/// Tells the <see cref="ComputedStalenessTracker"/> about reads and writes of the members computeds are about:
/// a read recalculates a stale computed first, a write marks what depends on the member as stale.
/// </summary>
public class AutoComputeProxyInterceptor(DbContext dbContext, IEntityType entityType) : IInterceptor
{
    private readonly InterceptedAccessors _accessors = InterceptedAccessors.For(entityType);
    private readonly ComputedStalenessTracker _tracker = TrackerOf(dbContext);

    // Run for the first proxy of a model: what cannot be intercepted is refused rather than silently missed
    private static ComputedStalenessTracker TrackerOf(DbContext dbContext)
    {
        AutoComputeProxiesModelValidator.EnsureValid(dbContext.Model);
        return dbContext.GetService<ComputedStalenessTracker>();
    }

    public virtual void Intercept(IInvocation invocation)
    {
        // Most calls are not about a computed or something it depends on: straight through
        if (!_accessors.TryGet(invocation.Method.Name, out var accessor))
        {
            invocation.Proceed();
            return;
        }

        if (accessor.WrittenMember is { } writtenMember)
        {
            invocation.Proceed();
            _tracker.MarkDependentsStale(writtenMember);
            return;
        }

        if (accessor.Computed is { } computed)
            _tracker.RecomputeIfStale(computed, invocation.Proxy);

        invocation.Proceed();

        if (accessor.WatchedCollection is { } collection)
            _tracker.WatchCollection(collection, invocation.ReturnValue as IEnumerable);
    }
}
