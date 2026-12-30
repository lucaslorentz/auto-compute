using System.Linq.Expressions;
using System.Reflection;
using ExpressiveSharp;
using ExpressiveSharp.Services;

namespace LLL.AutoCompute.ExpressiveSharp.Internal;

/// <summary>
/// Resolves members marked with <c>[Expressive]</c> (ExpressiveSharp) to the expression it generated for them. Register
/// it with <c>UseAutoCompute(c =&gt; c.AddExpressiveSharp())</c>, which also expands <c>[Expressive]</c> members in
/// computed expressions.
/// </summary>
public sealed class ExpressiveSharpExpressionResolver : IExpressionResolver
{
    private static readonly ExpressiveResolver _resolver = new();

    public LambdaExpression? Resolve(MemberInfo member, Type type)
    {
        // Expansion runs the override of the type, so that is the body to give
        var implementation = OverrideOn(member, type);
        return implementation.IsDefined(typeof(ExpressiveAttribute), inherit: true)
            ? _resolver.FindGeneratedExpression(implementation)
            : null;
    }

    // Expression trees name an overridden member by the class that declared it first, whatever it is used on
    private static MemberInfo OverrideOn(MemberInfo member, Type type)
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        MemberInfo? found = member switch
        {
            MethodInfo { IsVirtual: true } method => type.GetMethods(instance)
                .FirstOrDefault(m => m.GetBaseDefinition() == method.GetBaseDefinition()),
            PropertyInfo { GetMethod: { IsVirtual: true } getter } => type.GetProperties(instance)
                .FirstOrDefault(p => p.GetMethod?.GetBaseDefinition() == getter.GetBaseDefinition()),
            _ => null
        };

        // As seen by the class that declares it, not by the one it was looked up on
        return found?.DeclaringType!.GetMemberWithSameMetadataDefinitionAs(found) ?? member;
    }
}
