using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Castle.DynamicProxy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Proxies.Internal;

/// <summary>
/// Creates the registered interceptors. A type needs a public constructor whose parameters are only
/// <see cref="DbContext"/> and/or <see cref="IEntityType"/>; with several, the one with the most parameters is used.
/// </summary>
internal static class ProxyInterceptorFactory
{
    private static readonly ConcurrentDictionary<Type, Func<DbContext, IEntityType, IInterceptor>> Factories = new();

    public static IInterceptor Create(Type interceptorType, DbContext context, IEntityType entityType)
        => Factories.GetOrAdd(interceptorType, static type => Compile(type))(context, entityType);

    public static void Validate(Type interceptorType)
    {
        if (!typeof(IInterceptor).IsAssignableFrom(interceptorType) || interceptorType.IsAbstract || interceptorType.IsInterface)
            throw new InvalidOperationException(
                $"Proxy interceptor '{interceptorType.Name}' must be a concrete class implementing Castle.DynamicProxy.IInterceptor.");

        if (FindConstructor(interceptorType) is null)
            throw new InvalidOperationException(
                $"Proxy interceptor '{interceptorType.Name}' needs a public constructor whose parameters are only " +
                $"{nameof(DbContext)} and/or {nameof(IEntityType)}.");
    }

    private static ConstructorInfo? FindConstructor(Type type)
        => type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .Where(c => c.GetParameters().All(p => p.ParameterType == typeof(DbContext) || p.ParameterType == typeof(IEntityType)))
            .OrderByDescending(c => c.GetParameters().Length)
            .FirstOrDefault();

    private static Func<DbContext, IEntityType, IInterceptor> Compile(Type type)
    {
        Validate(type);

        var constructor = FindConstructor(type)!;
        var context = Expression.Parameter(typeof(DbContext), "context");
        var entityType = Expression.Parameter(typeof(IEntityType), "entityType");
        var arguments = constructor.GetParameters()
            .Select(p => p.ParameterType == typeof(DbContext) ? (Expression)context : entityType);

        return Expression.Lambda<Func<DbContext, IEntityType, IInterceptor>>(
            Expression.Convert(Expression.New(constructor, arguments), typeof(IInterceptor)),
            context, entityType).Compile();
    }
}
