using LLL.AutoCompute.EFCore.Proxies.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LLL.AutoCompute.EFCore;

public static class AutoComputeProxiesExtensions
{
    /// <summary>
    /// Recalculates a stale computed property when it is read, instead of only on <c>SaveChanges</c>, and marks what
    /// depends on a member as stale when it is written, through the entity proxies.
    /// </summary>
    /// <remarks>
    /// Needs <c>UseAutoCompute()</c> and at least one of <c>UseLazyLoadingProxies()</c> or <c>UseChangeTrackingProxies()</c>,
    /// in any order. Only proxies are intercepted, so create new entities with <c>CreateProxy</c>. Computed members and the
    /// members they depend on need a virtual getter (and a virtual setter, when they have one), collections they depend on
    /// must implement <see cref="System.Collections.Specialized.INotifyCollectionChanged"/>, and change tracking proxies need
    /// the <c>ChangingAndChangedNotificationsWithOriginalValues</c> strategy. The interceptor runs in the order
    /// <c>AddProxyInterceptor</c> and this method are called.
    /// </remarks>
    public static DbContextOptionsBuilder UseAutoComputeProxies(this DbContextOptionsBuilder optionsBuilder)
    {
        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(new AutoComputeProxiesOptionsExtension());

        return optionsBuilder.AddProxyInterceptor<AutoComputeProxyInterceptor>();
    }
}
