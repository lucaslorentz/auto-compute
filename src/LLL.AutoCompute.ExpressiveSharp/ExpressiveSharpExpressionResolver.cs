using System.Linq.Expressions;
using System.Reflection;
using ExpressiveSharp;

namespace LLL.AutoCompute.ExpressiveSharp;

/// <summary>
/// Resolves members marked with <c>[Expressive]</c> (ExpressiveSharp), by building <c>e =&gt; e.Member</c> and letting
/// ExpressiveSharp inline the expression it generated. Register it with
/// <c>UseAutoCompute(c =&gt; c.AddExpressionResolver&lt;ExpressiveSharpExpressionResolver&gt;())</c>, or just <c>AddExpressiveSharp()</c>.
/// </summary>
public sealed class ExpressiveSharpExpressionResolver : IExpressionResolver
{
    public LambdaExpression? Resolve(ExpressionResolverContext context)
    {
        var member = context.TryFindMember();
        if (member is null)
            return null;

        var entityType = context.EntityType;

        // Not ours: the next resolver can try
        if (!member.IsDefined(typeof(ExpressiveAttribute), inherit: true))
            return null;

        var parameter = Expression.Parameter(entityType, "e");

        Expression access;
        switch (member)
        {
            case MethodInfo { IsStatic: false } method:
                access = Expression.Call(parameter, method);
                break;
            case PropertyInfo { GetMethod.IsStatic: false } property:
                access = Expression.Property(parameter, property);
                break;
            default:
                return null;
        }

        return (LambdaExpression)Expression.Lambda(access, parameter).ExpandExpressives();
    }
}
