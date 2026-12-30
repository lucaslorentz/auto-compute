using LLL.AutoCompute.Internal;
using LLL.AutoCompute.EFCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;

namespace LLL.AutoCompute.EFCore.Metadata.Conventions;

// Scoped: everything is read from the options of the context whose model is being built, so contexts of different
// types never see each other's configuration, even when they share EF Core's internal service provider.
public class ComputedConventionSetPlugin(
    IDbContextOptions contextOptions,
    IServiceProvider serviceProvider
) : IConventionSetPlugin
{
    public ConventionSet ModifyConventions(ConventionSet conventionSet)
    {
        var extension = contextOptions.FindExtension<ComputedOptionsExtension>();
        var enableBackfill = extension?.EnableBackfillInMigrations ?? false;

        IExpressionResolver[] resolvers =
        [
            StaticMemberExpressionResolver.Instance,
            .. extension?.ExpressionResolvers ?? [],
        ];
        conventionSet.Add(new AutoComputedAttributeConvention(resolvers));
        var configurations = extension?.AnalyzerConfigurations ?? [];
        IComputedExpressionAnalyzer CreateAnalyzer(IModel model)
        {
            var analyzer = new ComputedExpressionAnalyzer()
                .AddDefaults()
                .AddObservedMemberAccessLocator(new EFCoreObservedMemberAccessLocator(model))
                .SetObservedEntityTypeResolver(new EFCoreObservedEntityTypeResolver(model));

            foreach (var configure in configurations)
                configure(serviceProvider, analyzer);

            return analyzer;
        }

        conventionSet.Add(new DesignTimeComputedConvention(CreateAnalyzer, enableBackfill));
        conventionSet.Add(new ComputedRuntimeConvention(CreateAnalyzer));

        return conventionSet;
    }
}
