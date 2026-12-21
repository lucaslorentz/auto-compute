using Microsoft.Extensions.DependencyInjection;

namespace LLL.AutoCompute.EFCore.Internal;

/// <summary>The default <see cref="IComputedExpressionAnalyzerFactory"/>; replace it with <c>ReplaceService</c>.</summary>
public sealed class ComputedExpressionAnalyzerFactory(
    IServiceProvider serviceProvider,
    IReadOnlyList<Action<IServiceProvider, ComputedExpressionAnalyzer>> configurations)
    : IComputedExpressionAnalyzerFactory
{
    public ComputedExpressionAnalyzer Create()
    {
        var analyzer = new ComputedExpressionAnalyzer().AddDefaults();

        foreach (var configurator in serviceProvider.GetServices<IAnalyzerConfigurator>())
            configurator.Configure(analyzer);

        foreach (var configure in configurations)
            configure(serviceProvider, analyzer);

        return analyzer;
    }
}
