using System.Linq.Expressions;
using System.Reflection;

namespace LLL.AutoCompute.Internal;

/// <summary>
/// Resolves a <c>static</c> field, property or parameterless method that already is an
/// <c>Expression&lt;Func&lt;TEntity, TValue&gt;&gt;</c>. Needs no expression generator.
/// </summary>
public sealed class StaticMemberExpressionResolver : IExpressionResolver
{
    public static StaticMemberExpressionResolver Instance { get; } = new();

    public LambdaExpression? Resolve(MemberInfo member, Type type)
    {
        var (isStatic, memberType) = member switch
        {
            FieldInfo field => (field.IsStatic, field.FieldType),
            PropertyInfo property => (property.GetMethod?.IsStatic ?? false, property.PropertyType),
            MethodInfo method when method.GetParameters().Length == 0 && !method.IsGenericMethodDefinition
                => (method.IsStatic, method.ReturnType),
            _ => (false, typeof(void)),
        };

        if (!isStatic || !typeof(LambdaExpression).IsAssignableFrom(memberType))
            return null;

        var value = member switch
        {
            FieldInfo field => field.GetValue(null),
            PropertyInfo property => property.GetValue(null),
            MethodInfo method => method.Invoke(null, null),
            _ => null,
        };

        return (LambdaExpression?)value
            ?? throw new InvalidOperationException(
                $"Static member '{member.DeclaringType?.Name}.{member.Name}' returned null. " +
                "If it is a static field, check the order of static initialization.");
    }
}
