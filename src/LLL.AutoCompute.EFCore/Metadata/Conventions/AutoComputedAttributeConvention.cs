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
class AutoComputedAttributeConvention(IReadOnlyList<IExpressionResolver> resolvers) : IModelFinalizingConvention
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

                var expression = ResolveExpression(entityType.ClrType, propertyInfo, attribute);
                RegisterMethod.MakeGenericMethod(entityType.ClrType, propertyInfo.PropertyType)
                    .Invoke(null, [builder, expression]);
            }
        }
    }

    private LambdaExpression ResolveExpression(Type entityClrType, PropertyInfo property, AutoComputeAttribute attribute)
    {
        var name = attribute.FromMember;
        var context = new ExpressionResolverContext(entityClrType, property, name, attribute.FromType);
        var prefix = $"[AutoCompute(FromMember = \"{name}\")] on '{Describe(property)}': ";

        LambdaExpression? expression = null;
        foreach (var resolver in resolvers)
        {
            try
            {
                expression = resolver.Resolve(context);
            }
            catch (InvalidOperationException e)
            {
                throw new InvalidOperationException(prefix + e.Message, e);
            }

            if (expression is not null)
                break;
        }

        if (expression is null)
        {
            // Nobody took it: if the member itself is unusable, say why before blaming the missing resolver.
            try
            {
                context.FindMember();
            }
            catch (InvalidOperationException e)
            {
                throw new InvalidOperationException(prefix + e.Message, e);
            }
        }

        if (expression is null)
            throw new InvalidOperationException(
                $"{prefix}no expression resolver handles '{name}'. Register one with " +
                "UseAutoCompute(c => c.AddExpressionResolver<...>()) (for example ExpressiveSharpExpressionResolver " +
                "from LLL.AutoCompute.ExpressiveSharp), " +
                "or make the member a static Expression<Func<TEntity, TValue>>.");

        if (expression.Parameters.Count != 1)
            throw new InvalidOperationException(
                $"{prefix}the expression for '{name}' must take exactly one parameter (the entity), but takes {expression.Parameters.Count}.");

        if (expression.ReturnType != property.PropertyType)
            throw new InvalidOperationException(
                $"{prefix}'{name}' returns {expression.ReturnType.ShortDisplay()} but the property is {property.PropertyType.ShortDisplay()}.");

        if (!expression.Parameters[0].Type.IsAssignableFrom(entityClrType))
            throw new InvalidOperationException(
                $"{prefix}the expression for '{name}' takes {expression.Parameters[0].Type.ShortDisplay()}, which '{entityClrType.Name}' is not assignable to.");

        if (context.FoundMember is not null && new ContainsMemberVisitor(context.FoundMember).Found(expression))
            throw new InvalidOperationException(
                $"{prefix}'{name}' has no generated expression. The generator that should have produced it " +
                "(for example [Expressive]) did not run for it: check the attribute and that the " +
                "project defining the entity references the generator package.");

        return expression;
    }

    private static void Register<TEntity, TProperty>(IConventionPropertyBuilder builder, LambdaExpression expression)
        where TEntity : class
    {
        var parameter = Expression.Parameter(typeof(TEntity), expression.Parameters[0].Name);
        var body = new ReplaceParameter(expression.Parameters[0], parameter).Visit(expression.Body)!;
        var typedExpression = Expression.Lambda<Func<TEntity, TProperty>>(body, parameter);
        builder.HasAnnotation(AutoComputeAnnotationNames.MemberFactory,
            ComputedMemberFactory.CreateComputedPropertyFactory(typedExpression,
                ChangeCalculatorFactory<TProperty>.Instance.CurrentValue()), fromDataAnnotation: true);
        builder.HasAnnotation(AutoComputeAnnotationNames.RawExpression, typedExpression, fromDataAnnotation: true);
    }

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
