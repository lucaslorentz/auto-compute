using LLL.AutoCompute.EFCore.Caching;
using LLL.AutoCompute.EFCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace LLL.AutoCompute.EFCore.Internal;

public class ComputedOptionsExtension : IDbContextOptionsExtension
{
    public DbContextOptionsExtensionInfo Info => new ComputedOptionsExtensionInfo(this);

    public List<Action<IServiceProvider, ComputedExpressionAnalyzer>> AnalyzerConfigurations { get; } = [];

    public bool EnableBackfillInMigrations { get; set; }

    public IList<IExpressionResolver> ExpressionResolvers { get; } = [];

    public void ApplyServices(IServiceCollection services)
    {
        services.AddSingleton<IConcurrentCreationCache, ConcurrentCreationMemoryCache>();
        services.AddScoped<IConventionSetPlugin, ComputedConventionSetPlugin>();

        if (EnableBackfillInMigrations)
            services.AddScoped<IMigrationsModelDiffer, AutoComputeMigrationsModelDiffer>();
    }

    public void Validate(IDbContextOptions options)
    {
    }

    private class ComputedOptionsExtensionInfo(IDbContextOptionsExtension extension)
        : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;
        public override string LogFragment => string.Empty;
        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
        {
        }

        // EF Core caches its internal service provider by these. What ApplyServices registers depends on
        // the backfill flag, and the convention set (hence the cached model) on the resolver types.
        private ComputedOptionsExtension Typed => (ComputedOptionsExtension)Extension;

        public override int GetServiceProviderHashCode()
        {
            var hash = new HashCode();
            hash.Add(Typed.EnableBackfillInMigrations);
            foreach (var resolverType in ResolverTypes(Typed))
                hash.Add(resolverType);
            return hash.ToHashCode();
        }

        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other)
            => other is ComputedOptionsExtensionInfo { Typed: var otherExtension }
                && otherExtension.EnableBackfillInMigrations == Typed.EnableBackfillInMigrations
                && ResolverTypes(otherExtension).SequenceEqual(ResolverTypes(Typed));

        private static IEnumerable<Type> ResolverTypes(ComputedOptionsExtension extension)
            => extension.ExpressionResolvers.Select(r => r.GetType());
    }
}
