using System.Linq.Expressions;
using LLL.AutoCompute.EFCore.Caching;
using LLL.AutoCompute.EFCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace LLL.AutoCompute.EFCore.Internal;

public class ComputedOptionsExtension : IDbContextOptionsExtension
{
    public DbContextOptionsExtensionInfo Info => new ComputedOptionsExtensionInfo(this);

    public Func<IServiceProvider, IModel, IComputedExpressionAnalyzer>? AnalyzerFactory { get; set; }

    public List<Action<IServiceProvider, ComputedExpressionAnalyzer>> AnalyzerConfigurations { get; } = [];

    public bool EnableBackfillInMigrations { get; set; }

    public List<Type> ResolverTypes { get; } = [];

    public List<Type> AnalyzerConfiguratorTypes { get; } = [];

    public void ApplyServices(IServiceCollection services)
    {
        services.AddSingleton(s => new Func<IModel, IComputedExpressionAnalyzer>((model) =>
        {
            return AnalyzerFactory is not null
                ? AnalyzerFactory(s, model)
                : DefaultAnalyzerFactory(s, model);
        }));

        foreach (var resolverType in ResolverTypes)
            services.AddSingleton(typeof(IExpressionResolver), resolverType);

        foreach (var configuratorType in AnalyzerConfiguratorTypes)
            services.AddSingleton(typeof(IAnalyzerConfigurator), configuratorType);

        services.AddSingleton<IConcurrentCreationCache, ConcurrentCreationMemoryCache>();
        services.AddScoped<IConventionSetPlugin, ComputedConventionSetPlugin>();

        if (EnableBackfillInMigrations)
            services.AddScoped<IMigrationsModelDiffer, AutoComputeMigrationsModelDiffer>();
    }

    public void Validate(IDbContextOptions options)
    {
    }

    private IComputedExpressionAnalyzer DefaultAnalyzerFactory(
        IServiceProvider service, IModel model)
    {
        var analyzer = new ComputedExpressionAnalyzer()
            .AddDefaults()
            .AddObservedMemberAccessLocator(new EFCoreObservedMemberAccessLocator(model))
            .SetObservedEntityTypeResolver(new EFCoreObservedEntityTypeResolver(model));

        foreach (var configure in service.GetServices<IAnalyzerConfigurator>())
            configure.Configure(analyzer);

        foreach (var customize in AnalyzerConfigurations)
            customize(service, analyzer);

        return analyzer;
    }

    private class ComputedOptionsExtensionInfo(IDbContextOptionsExtension extension)
        : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;
        public override string LogFragment => string.Empty;
        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
        {
        }

        // EF Core caches its internal service provider by these. What ApplyServices registers depends on the backfill
        // flag and on the registered types, and the convention set (hence the cached model) on the resolver types.
        private ComputedOptionsExtension Typed => (ComputedOptionsExtension)Extension;

        public override int GetServiceProviderHashCode()
        {
            var hash = new HashCode();
            hash.Add(Typed.EnableBackfillInMigrations);
            foreach (var type in Typed.ResolverTypes)
                hash.Add(type);
            hash.Add(0);
            foreach (var type in Typed.AnalyzerConfiguratorTypes)
                hash.Add(type);
            return hash.ToHashCode();
        }

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other)
            => other is ComputedOptionsExtensionInfo { Typed: var otherExtension }
                && otherExtension.EnableBackfillInMigrations == Typed.EnableBackfillInMigrations
                && otherExtension.ResolverTypes.SequenceEqual(Typed.ResolverTypes)
                && otherExtension.AnalyzerConfiguratorTypes.SequenceEqual(Typed.AnalyzerConfiguratorTypes);
    }
}
