using LLL.AutoCompute.EFCore.Internal;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Proxies.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace LLL.AutoCompute.EFCore.Proxies.Internal;

/// <summary>Registers the <see cref="ComputedStalenessTracker"/>; added by <c>UseAutoComputeProxies()</c>.</summary>
public class AutoComputeProxiesOptionsExtension : IDbContextOptionsExtension
{
    public DbContextOptionsExtensionInfo Info => new ExtensionInfo(this);

    public void ApplyServices(IServiceCollection services)
    {
        services.AddScoped<ComputedStalenessTracker>();
        services.AddScoped<IComputedUpdateListener>(sp => sp.GetRequiredService<ComputedStalenessTracker>());
        services.AddScoped<IResettableService>(sp => sp.GetRequiredService<ComputedStalenessTracker>());
    }

    public void Validate(IDbContextOptions options)
    {
        if (options.FindExtension<ComputedOptionsExtension>() is null)
            throw new InvalidOperationException(
                "UseAutoComputeProxies needs AutoCompute: call UseAutoCompute() on the same options builder.");

        if (options.FindExtension<ProxiesOptionsExtension>() is not { UseProxies: true })
            throw new InvalidOperationException(
                "UseAutoComputeProxies needs entity proxies: call at least one of UseLazyLoadingProxies() or UseChangeTrackingProxies() " +
                "on the same options builder. Entities created with new instead of CreateProxy are not proxies.");
    }

    private sealed class ExtensionInfo(AutoComputeProxiesOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;

        public override string LogFragment => "using AutoCompute proxies ";

        public override int GetServiceProviderHashCode() => 0;

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;

        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
            => debugInfo["AutoComputeProxies"] = "true";
    }
}
