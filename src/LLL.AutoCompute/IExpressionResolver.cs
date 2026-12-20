using System.Linq.Expressions;

namespace LLL.AutoCompute;

/// <summary>
/// Turns the member a declaration points to into the expression that computes the property, so the core does not
/// depend on any expression generator (ExpressiveSharp, Projectables, in-house ones...). Resolvers are registered by
/// type and must behave the same for every instance of a type, because EF Core shares its internal service provider
/// by the registered types.
/// </summary>
public interface IExpressionResolver
{
    /// <summary>
    /// Returns <c>entity =&gt; value</c> for the declaration described by <paramref name="context"/>, or <c>null</c>
    /// when this resolver does not handle it, so the next one is tried. Throws <see cref="InvalidOperationException"/>
    /// for a declaration it should handle but cannot.
    /// </summary>
    LambdaExpression? Resolve(ExpressionResolverContext context);
}
