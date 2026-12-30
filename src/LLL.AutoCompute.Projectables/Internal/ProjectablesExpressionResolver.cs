using System.Linq.Expressions;
using System.Reflection;
using EntityFrameworkCore.Projectables;
using EntityFrameworkCore.Projectables.Services;

namespace LLL.AutoCompute.Projectables.Internal;

/// <summary>
/// Resolves members marked with <c>[Projectable]</c> (EntityFrameworkCore.Projectables) to the expression it generated
/// for them. Register it with <c>UseAutoCompute(c =&gt; c.AddProjectables())</c>, which also expands <c>[Projectable]</c>
/// members in computed expressions.
/// </summary>
public sealed class ProjectablesExpressionResolver : IExpressionResolver
{
    private static readonly ProjectionExpressionResolver _resolver = new();

    public LambdaExpression? Resolve(MemberInfo member, Type type)
        => member.IsDefined(typeof(ProjectableAttribute), inherit: true)
            ? _resolver.FindGeneratedExpression(member)
            : null;
}
