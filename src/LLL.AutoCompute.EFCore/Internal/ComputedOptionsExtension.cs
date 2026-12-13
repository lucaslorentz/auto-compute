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

    public List<Action<IServiceProvider, IModel, ComputedExpressionAnalyzer>> AnalyzerConfigurations { get; } = [];

    public IList<Func<LambdaExpression, LambdaExpression>> ExpressionModifiers { get; } = [];

    public bool EnableBackfillInMigrations { get; set; }

    public void ApplyServices(IServiceCollection services)
    {
        services.AddSingleton(s => new Func<IModel, IComputedExpressionAnalyzer>((model) =>
        {
            return AnalyzerFactory is not null
                ? AnalyzerFactory(s, model)
                : DefaultAnalyzerFactory(s, model);
        }));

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

        foreach (var customize in AnalyzerConfigurations)
            customize(service, model, analyzer);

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

        // EF Core caches its internal service provider by these. ApplyServices registers the migrations differ only
        // with EnableBackfillInMigrations, so contexts with and without it must not share a provider.
        private ComputedOptionsExtension Typed => (ComputedOptionsExtension)Extension;

        public override int GetServiceProviderHashCode() => Typed.EnableBackfillInMigrations.GetHashCode();

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other)
            => other is ComputedOptionsExtensionInfo { Typed: var otherExtension }
                && otherExtension.EnableBackfillInMigrations == Typed.EnableBackfillInMigrations;
    }
}
