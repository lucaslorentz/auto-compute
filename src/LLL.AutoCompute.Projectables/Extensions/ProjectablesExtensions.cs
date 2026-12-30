using LLL.AutoCompute.Projectables.Internal;
using EntityFrameworkCore.Projectables.Extensions;
using LLL.AutoCompute.Projectables;

// In the namespace of UseAutoCompute, so it is found with the same using
namespace LLL.AutoCompute.EFCore;

public static class ProjectablesExtensions
{
    /// <summary>
    /// Adds Projectables support: <c>[AutoCompute(FromMember = ...)]</c> can point to a <c>[Projectable]</c> member,
    /// and calls to <c>[Projectable]</c> members in computed expressions declared with the fluent API are expanded.
    /// </summary>
    public static TBuilder AddProjectables<TBuilder>(this TBuilder builder) where TBuilder : IAutoComputeBuilder
    {
        builder.AddExpressionResolver(new ProjectablesExpressionResolver());
        builder.ConfigureAnalyzer((_, analyzer) => analyzer.AddExpressionModifier(expression => expression.ExpandProjectables()));
        return builder;
    }
}
