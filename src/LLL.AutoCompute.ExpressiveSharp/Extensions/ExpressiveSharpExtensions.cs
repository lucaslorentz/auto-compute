using LLL.AutoCompute.ExpressiveSharp.Internal;
using ExpressiveSharp;
using LLL.AutoCompute.ExpressiveSharp;

// In the namespace of UseAutoCompute, so it is found with the same using
namespace LLL.AutoCompute.EFCore;

public static class ExpressiveSharpExtensions
{
    /// <summary>
    /// Adds ExpressiveSharp support: <c>[AutoCompute(FromMember = ...)]</c> can point to an <c>[Expressive]</c> member,
    /// and calls to <c>[Expressive]</c> members in computed expressions declared with the fluent API are expanded.
    /// </summary>
    public static TBuilder AddExpressiveSharp<TBuilder>(this TBuilder builder) where TBuilder : IAutoComputeBuilder
    {
        builder.AddExpressionResolver(new ExpressiveSharpExpressionResolver());
        builder.ConfigureAnalyzer((_, analyzer) => analyzer.AddExpressionModifier(expression => expression.ExpandExpressives()));
        return builder;
    }
}
