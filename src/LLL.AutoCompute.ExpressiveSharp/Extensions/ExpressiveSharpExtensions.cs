using ExpressiveSharp;

// In the namespace of UseAutoCompute, so it is found with the same using
namespace LLL.AutoCompute.EFCore;

public static class ExpressiveSharpExtensions
{
    /// <summary>
    /// Adds ExpressiveSharp support: calls to <c>[Expressive]</c> members are expanded into the expressions ExpressiveSharp
    /// generated for them, both in computed expressions declared with the fluent API and in the members
    /// <c>[AutoCompute(FromMember = ...)]</c> points to.
    /// </summary>
    public static TBuilder AddExpressiveSharp<TBuilder>(this TBuilder builder) where TBuilder : IAutoComputeBuilder
    {
        builder.ConfigureAnalyzer((_, analyzer) => analyzer.AddExpressionModifier(expression => expression.ExpandExpressives()));
        return builder;
    }
}
