using System.Linq.Expressions;
using System.Reflection;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace LLL.AutoCompute.EFCore.Metadata.Conventions;

/// <summary>
/// Registers computed properties declared with <see cref="AutoComputeAttribute"/>.
/// Anything configured through the fluent API takes precedence.
/// </summary>
class AutoComputedAttributeConvention : IModelFinalizingConvention
{
    private static readonly MethodInfo RegisterMethod = typeof(AutoComputedAttributeConvention)
        .GetMethod(nameof(Register), BindingFlags.NonPublic | BindingFlags.Static)!;

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes().OrderBy(e => e.GetAllBaseTypes().Count()).ToArray())
        {
            foreach (var propertyInfo in entityType.ClrType.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                var attribute = propertyInfo.GetCustomAttribute<AutoComputeAttribute>(inherit: false);
                if (attribute is null
                    || entityType.FindIgnoredConfigurationSource(propertyInfo.Name) is not null
                    || entityType.BaseType?.FindProperty(propertyInfo.Name) is not null)
                    continue;

                var builder = entityType.Builder.Property(propertyInfo, fromDataAnnotation: true)
                    ?? throw new InvalidOperationException(
                        $"Cannot map [AutoCompute] property '{Describe(propertyInfo)}'. " +
                        "It must be a settable property (the setter may be private) of a type EF Core can map.");

                if (((IReadOnlyProperty)builder.Metadata).GetComputedFactory() is not null)
                    continue;

                var (expression, called) = BuildExpression(entityType.ClrType, propertyInfo, attribute);
                RegisterMethod.MakeGenericMethod(entityType.ClrType, propertyInfo.PropertyType)
                    .Invoke(null, [builder, expression, called, Prefix(propertyInfo, attribute)]);
            }
        }
    }

    /// <summary>
    /// The expression of a declaration: the value of a static <c>Expression&lt;Func&lt;TEntity, TValue&gt;&gt;</c>
    /// member, or a call to an instance member of the entity (<c>e =&gt; e.Member</c>), which an expression modifier
    /// of the analyzer has to expand (<c>AddExpressiveSharp()</c> does it for <c>[Expressive]</c> members). The called
    /// member is returned to check that it was expanded.
    /// </summary>
    private static (LambdaExpression Expression, MemberInfo? Called) BuildExpression(
        Type entityClrType, PropertyInfo property, AutoComputeAttribute attribute)
    {
        var name = attribute.FromMember;
        var prefix = Prefix(property, attribute);
        var fromType = attribute.FromType ?? property.DeclaringType!;
        var member = FindMember(fromType, name, prefix);

        var (isStatic, memberType) = member switch
        {
            FieldInfo field => (field.IsStatic, field.FieldType),
            PropertyInfo p => (p.GetMethod?.IsStatic ?? false, p.PropertyType),
            MethodInfo method => (method.IsStatic, method.ReturnType),
            _ => throw new InvalidOperationException($"{prefix}'{name}' is not a field, property or method."),
        };

        LambdaExpression expression;
        MemberInfo? called = null;
        if (isStatic)
        {
            if (!typeof(LambdaExpression).IsAssignableFrom(memberType))
                throw new InvalidOperationException(
                    $"{prefix}static member '{fromType.Name}.{name}' must be an Expression<Func<{entityClrType.Name}, ...>>, " +
                    $"but it is {memberType.ShortDisplay()}. Instance members of the entity are called and expanded instead.");

            var value = member switch
            {
                FieldInfo field => field.GetValue(null),
                PropertyInfo p => p.GetValue(null),
                _ => ((MethodInfo)member).Invoke(null, null),
            };
            expression = (LambdaExpression?)value
                ?? throw new InvalidOperationException(
                    $"{prefix}static member '{fromType.Name}.{name}' returned null. " +
                    "If it is a static field, check the order of static initialization.");

            if (expression.Parameters.Count != 1)
                throw new InvalidOperationException(
                    $"{prefix}the expression of '{name}' must take exactly one parameter (the entity), but takes {expression.Parameters.Count}.");

            if (!expression.Parameters[0].Type.IsAssignableFrom(entityClrType))
                throw new InvalidOperationException(
                    $"{prefix}the expression of '{name}' takes {expression.Parameters[0].Type.ShortDisplay()}, which '{entityClrType.Name}' is not assignable to.");
        }
        else
        {
            if (!member.DeclaringType!.IsAssignableFrom(entityClrType))
                throw new InvalidOperationException(
                    $"{prefix}'{name}' is an instance member of '{member.DeclaringType.Name}', not of the entity. " +
                    "A member of another type must be a static Expression<Func<TEntity, TValue>>.");

            var parameter = Expression.Parameter(entityClrType, "e");
            Expression access = member switch
            {
                FieldInfo field => Expression.Field(parameter, field),
                PropertyInfo p => Expression.Property(parameter, p),
                _ => Expression.Call(parameter, (MethodInfo)member),
            };
            expression = Expression.Lambda(access, parameter);
            called = member;
        }

        if (expression.ReturnType != property.PropertyType)
            throw new InvalidOperationException(
                $"{prefix}'{name}' returns {expression.ReturnType.ShortDisplay()} but the property is {property.PropertyType.ShortDisplay()}.");

        return (expression, called);
    }

    private const BindingFlags AllMembers = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>The field, property or parameterless method named <paramref name="name"/> declared by <paramref name="type"/>.</summary>
    private static MemberInfo FindMember(Type type, string name, string prefix)
    {
        var candidates = type.GetMember(name, AllMembers)
            .Where(m => m is FieldInfo or PropertyInfo or MethodInfo { IsSpecialName: false })
            .ToArray();

        if (candidates.Length == 0)
            throw new InvalidOperationException($"{prefix}no method, property or field named '{name}' was found on '{type.Name}'.");

        // A name can be overloaded: the computation is the parameterless one
        var member = candidates.FirstOrDefault(m => m is FieldInfo or PropertyInfo
                || m is MethodInfo { IsGenericMethodDefinition: false } method && method.GetParameters().Length == 0)
            ?? throw new InvalidOperationException(
                $"{prefix}'{name}' has no parameterless overload. The member must be parameterless and return a value.");

        if (member is MethodInfo { ReturnType: var returnType } && returnType == typeof(void))
            throw new InvalidOperationException($"{prefix}'{name}' must return a value.");

        return member;
    }

    private static void Register<TEntity, TProperty>(
        IConventionPropertyBuilder builder, LambdaExpression expression, MemberInfo? called, string prefix)
        where TEntity : class
    {
        var parameter = Expression.Parameter(typeof(TEntity), expression.Parameters[0].Name);
        var body = new ReplaceParameter(expression.Parameters[0], parameter).Visit(expression.Body)!;
        var typedExpression = Expression.Lambda<Func<TEntity, TProperty>>(body, parameter);
        var factory = ComputedMemberFactory.CreateComputedPropertyFactory(typedExpression,
            ChangeCalculatorFactory<TProperty>.Instance.CurrentValue());

        if (called is not null)
        {
            // The call has to be expanded by the expression modifiers: say so before the analyzer fails on an opaque call.
            var create = factory;
            factory = (analyzer, property) =>
            {
                if (new ContainsMemberVisitor(called).Found(analyzer.RunExpressionModifiers(typedExpression)))
                    throw new InvalidOperationException(
                        $"{prefix}nothing expanded '{called.Name}' into an expression. Mark it [Expressive] and call " +
                        "AddExpressiveSharp() inside UseAutoCompute (package LLL.AutoCompute.ExpressiveSharp; the project " +
                        "defining the entity must reference the ExpressiveSharp generator), expand it with an expression " +
                        "modifier in ConfigureAnalyzer, or make it a static Expression<Func<TEntity, TValue>>.");
                return create(analyzer, property);
            };
        }

        builder.HasAnnotation(AutoComputeAnnotationNames.MemberFactory, factory, fromDataAnnotation: true);
        builder.HasAnnotation(AutoComputeAnnotationNames.RawExpression, typedExpression, fromDataAnnotation: true);
    }

    private static string Prefix(PropertyInfo property, AutoComputeAttribute attribute)
        => $"[AutoCompute(FromMember = \"{attribute.FromMember}\")] on '{Describe(property)}': ";

    private static string Describe(PropertyInfo property) => $"{property.DeclaringType!.Name}.{property.Name}";

    private sealed class ReplaceParameter(ParameterExpression original, ParameterExpression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == original ? replacement : node;
    }

    /// <summary>Detects the member still being called/read in the expanded expression, i.e. nothing expanded it.</summary>
    private sealed class ContainsMemberVisitor(MemberInfo target) : ExpressionVisitor
    {
        private bool _found;

        public bool Found(Expression expression)
        {
            Visit(expression);
            return _found;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method == target)
                _found = true;
            return base.VisitMethodCall(node);
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Member == target)
                _found = true;
            return base.VisitMember(node);
        }
    }
}

file static class TypeDisplayExtensions
{
    public static string ShortDisplay(this Type type)
        => type.IsGenericType
            ? type.Name[..type.Name.IndexOf('`')] + "<" + string.Join(", ", type.GetGenericArguments().Select(ShortDisplay)) + ">"
            : type.Name;
}
