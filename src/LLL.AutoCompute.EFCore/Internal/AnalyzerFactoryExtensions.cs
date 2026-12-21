using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Internal;

static class AnalyzerFactoryExtensions
{
    /// <summary>The analyzer of a model: what the factory creates plus what depends on the model, which comes last.</summary>
    public static IComputedExpressionAnalyzer CreateAnalyzer(this IComputedExpressionAnalyzerFactory factory, IModel model)
        => factory.Create()
            .AddObservedMemberAccessLocator(new EFCoreObservedMemberAccessLocator(model))
            .SetObservedEntityTypeResolver(new EFCoreObservedEntityTypeResolver(model));
}
