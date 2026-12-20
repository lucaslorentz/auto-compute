using System.Linq.Expressions;
using System.Reflection;

namespace LLL.AutoCompute;

/// <summary>
/// Resolves a <c>static</c> field, property or parameterless method that already is an
/// <c>Expression&lt;Func&lt;TEntity, TValue&gt;&gt;</c>. Needs no expression generator.
/// </summary>
public sealed class StaticMemberExpressionResolver : IExpressionResolver
{
    public static StaticMemberExpressionResolver Instance { get; } = new();

    public LambdaExpression? Resolve(ExpressionResolverContext context)
    {
        var member = context.TryFindMember();
        if (member is null)
            return null;

        var entityType = context.EntityType;

        var (isStatic, memberType) = member switch
        {
            FieldInfo field => (field.IsStatic, field.FieldType),
            PropertyInfo property => (property.GetMethod?.IsStatic ?? false, property.PropertyType),
            MethodInfo method => (method.IsStatic, method.ReturnType),
            _ => (false, typeof(void)),
        };

        if (!isStatic)
            return null;

        if (!typeof(LambdaExpression).IsAssignableFrom(memberType))
            throw new InvalidOperationException(
                $"Static member '{member.DeclaringType?.Name}.{member.Name}' must be an Expression<Func<{entityType.Name}, ...>>, " +
                $"but it is {memberType.Name}.");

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
