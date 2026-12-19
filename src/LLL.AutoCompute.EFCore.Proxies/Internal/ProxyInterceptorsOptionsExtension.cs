using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Proxies.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LLL.AutoCompute.EFCore.Proxies.Internal;

/// <summary>
/// The interceptor types registered with <c>AddProxyInterceptor</c>, in registration order. They are read from the
/// options of the context creating each proxy, so they are not part of the key EF Core shares its internal service
/// provider by: contexts with different interceptors can share one.
/// </summary>
public class ProxyInterceptorsOptionsExtension(IReadOnlyList<Type>? interceptorTypes = null) : IDbContextOptionsExtension
{
    public IReadOnlyList<Type> InterceptorTypes { get; } = interceptorTypes ?? [];

    public DbContextOptionsExtensionInfo Info => new ExtensionInfo(this);

    /// <summary>Adding a type twice is ignored: the first one decides its position.</summary>
    public ProxyInterceptorsOptionsExtension WithInterceptor(Type interceptorType)
        => InterceptorTypes.Contains(interceptorType)
            ? this
            : new ProxyInterceptorsOptionsExtension([.. InterceptorTypes, interceptorType]);

    public void ApplyServices(IServiceCollection services)
        => services.Replace(ServiceDescriptor.Singleton<IProxyFactory, ExtensibleProxyFactory>());

    public void Validate(IDbContextOptions options)
    {
        if (options.FindExtension<ProxiesOptionsExtension>() is not { UseProxies: true })
            throw new InvalidOperationException(
                "AddProxyInterceptor needs entity proxies: call at least one of UseLazyLoadingProxies() or UseChangeTrackingProxies() " +
                "on the same options builder (before or after AddProxyInterceptor).");

        foreach (var type in InterceptorTypes)
            ProxyInterceptorFactory.Validate(type);
    }

    private sealed class ExtensionInfo(ProxyInterceptorsOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;

        public override string LogFragment => "using proxy interceptors ";

        public override int GetServiceProviderHashCode() => 0;

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
            => debugInfo["ProxyInterceptors"] = string.Join(",", ((ProxyInterceptorsOptionsExtension)Extension).InterceptorTypes.Select(t => t.Name));
    }
}
