using Castle.DynamicProxy;
using LLL.AutoCompute.EFCore.Proxies.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LLL.AutoCompute.EFCore;

public static class ProxyInterceptorsExtensions
{
    /// <summary>
    /// Adds a Castle interceptor to the entity proxies EF Core creates, so it needs at least one of
    /// <c>UseLazyLoadingProxies</c> or <c>UseChangeTrackingProxies</c> (before or after this).
    /// </summary>
    /// <typeparam name="TInterceptor">
    /// Created for each proxy. Its constructor can take the <see cref="DbContext"/> creating the proxy and/or the
    /// <see cref="Microsoft.EntityFrameworkCore.Metadata.IEntityType"/> being proxied. Registered by type so contexts
    /// with the same options keep sharing EF Core's internal service provider.
    /// </typeparam>
    /// <remarks>
    /// The chain is EF Core's lazy loading interceptor, then the interceptors added here in the order they were added
    /// (the same type twice is ignored), then EF Core's property changed and changing interceptors.
    /// </remarks>
    public static DbContextOptionsBuilder AddProxyInterceptor<TInterceptor>(this DbContextOptionsBuilder optionsBuilder)
        where TInterceptor : class, IInterceptor
        => optionsBuilder.AddProxyInterceptor(typeof(TInterceptor));

    /// <inheritdoc cref="AddProxyInterceptor{TInterceptor}(DbContextOptionsBuilder)"/>
    public static DbContextOptionsBuilder AddProxyInterceptor(this DbContextOptionsBuilder optionsBuilder, Type interceptorType)
    {
        var extension = optionsBuilder.Options.FindExtension<ProxyInterceptorsOptionsExtension>()
            ?? new ProxyInterceptorsOptionsExtension();

        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(extension.WithInterceptor(interceptorType));
        return optionsBuilder;
    }
}
