using System.Linq.Expressions;
using System.Reflection;
using EntityFrameworkCore.Projectables;
using EntityFrameworkCore.Projectables.Extensions;

namespace LLL.AutoCompute.Projectables;

/// <summary>
/// Resolves members marked with <c>[Projectable]</c> (EntityFrameworkCore.Projectables) to the expression Projectables
/// generated for them, by expanding <c>e =&gt; e.Member</c>. Register it with
/// <c>UseAutoCompute(c =&gt; c.AddProjectables())</c>, which also expands <c>[Projectable]</c> members in fluent expressions.
/// </summary>
public sealed class ProjectablesExpressionResolver : IExpressionResolver
{
    public LambdaExpression? Resolve(ExpressionResolverContext context)
    {
        var member = context.TryFindMember();
        if (member is null)
            return null;

        // Not ours: the next resolver can try
        var attribute = member.GetCustomAttribute<ProjectableAttribute>(inherit: true);
        if (attribute is null)
            return null;

        if (member is not (MethodInfo { IsStatic: false } or PropertyInfo { GetMethod.IsStatic: false }))
            return null;

        // Expanding the call also expands calls to other [Projectable] members
        var parameter = Expression.Parameter(context.EntityType, "e");
        Expression access = member is MethodInfo method
            ? Expression.Call(parameter, method)
            : Expression.Property(parameter, (PropertyInfo)member);
        return (LambdaExpression)Expression.Lambda(access, parameter).ExpandProjectables();
    }
}
