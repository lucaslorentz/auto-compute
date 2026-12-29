using System.Linq.Expressions;
using System.Reflection;
using ExpressiveSharp;
using ExpressiveSharp.Services;

namespace LLL.AutoCompute.ExpressiveSharp;

/// <summary>
/// Resolves members marked with <c>[Expressive]</c> (ExpressiveSharp) to the expression it generated for them. Register
/// it with <c>UseAutoCompute(c =&gt; c.AddExpressiveSharp())</c>, which also expands <c>[Expressive]</c> members in
/// computed expressions.
/// </summary>
public sealed class ExpressiveSharpExpressionResolver : IExpressionResolver
{
    private static readonly ExpressiveResolver _resolver = new();

    public LambdaExpression? Resolve(MemberInfo member, Type type)
        => member.IsDefined(typeof(ExpressiveAttribute), inherit: true)
            ? _resolver.FindGeneratedExpression(member)
            : null;
}
