using System.Linq.Expressions;
using System.Reflection;
using ExpressiveSharp;
using ExpressiveSharp.Services;

namespace LLL.AutoCompute.ExpressiveSharp;

/// <summary>
/// Resolves members marked with <c>[Expressive]</c> (ExpressiveSharp) to the expression ExpressiveSharp generated for
/// them, by expanding <c>e =&gt; e.Member</c>. Register it with
/// <c>UseAutoCompute(c =&gt; c.AddExpressiveSharp())</c>, which also expands <c>[Expressive]</c> members in fluent expressions.
/// </summary>
public sealed class ExpressiveSharpExpressionResolver : IExpressionResolver
{
    public LambdaExpression? Resolve(ExpressionResolverContext context)
    {
        var member = context.TryFindMember();
        if (member is null)
            return null;

        // Not ours: the next resolver can try
        var attribute = member.GetCustomAttribute<ExpressiveAttribute>(inherit: true);
        if (attribute is null)
            return null;

        if (member is not (MethodInfo { IsStatic: false } or PropertyInfo { GetMethod.IsStatic: false }))
            return null;

        try
        {
            // Fails when the generator did not produce the member's expression
            new ExpressiveResolver().FindGeneratedExpression(member, attribute);
        }
        catch (InvalidOperationException e)
        {
            throw new InvalidOperationException(
                $"'{member.Name}' is marked [Expressive] but ExpressiveSharp has no generated expression for it. " +
                "Check that the project defining it references the ExpressiveSharp package, whose generator produces it.", e);
        }

        // Expanding the call, rather than taking the generated body above, dispatches a virtual member to the override of
        // the runtime type and expands calls to other [Expressive] members.
        var parameter = Expression.Parameter(context.EntityType, "e");
        Expression access = member is MethodInfo method
            ? Expression.Call(parameter, method)
            : Expression.Property(parameter, (PropertyInfo)member);
        return (LambdaExpression)Expression.Lambda(access, parameter).ExpandExpressives();
    }
}
