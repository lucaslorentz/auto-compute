using ExpressiveSharp;

namespace LLL.AutoCompute.ExpressiveSharp;

/// <summary>Expands the calls to <c>[Expressive]</c> members inside the computed expressions.</summary>
public sealed class ExpressiveSharpAnalyzerConfigurator : IAnalyzerConfigurator
{
    public void Configure(ComputedExpressionAnalyzer analyzer)
        => analyzer.AddExpressionModifier(expression => expression.ExpandExpressives());
}
