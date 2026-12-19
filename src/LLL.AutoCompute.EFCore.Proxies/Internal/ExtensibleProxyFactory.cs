using System.ComponentModel;
using System.Reflection;
using Castle.DynamicProxy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Proxies.Internal;
using IInterceptor = Castle.DynamicProxy.IInterceptor;

namespace LLL.AutoCompute.EFCore.Proxies.Internal;

// Based on ProxyFactory from Microsoft.EntityFrameworkCore.Proxies (https://github.com/dotnet/efcore),
// licensed to the .NET Foundation under the MIT license.

/// <summary>
/// EF Core's <see cref="IProxyFactory"/> with the interceptors added by <c>AddProxyInterceptor</c> in the chain: EF Core's
/// lazy loading interceptor, then the added ones, then EF Core's property changed and changing interceptors.
/// EF Core builds that chain in a private method, so this follows its implementation (the same in EF Core 10 and 11).
/// </summary>
public class ExtensibleProxyFactory : IProxyFactory
{
    private static readonly Type ProxyLazyLoaderInterface = typeof(IProxyLazyLoader);
    private static readonly Type NotifyPropertyChangedInterface = typeof(INotifyPropertyChanged);
    private static readonly Type NotifyPropertyChangingInterface = typeof(INotifyPropertyChanging);
    private static readonly ProxyGenerationOptions GenerationOptions = new(new ClonelessProxyGenerationHook());

    private readonly ProxyGenerator _generator = new();

    public virtual object Create(DbContext context, Type type, params object[] constructorArguments)
    {
        var entityType = context.Model.FindRuntimeEntityType(type);
        if (entityType == null)
        {
            if (context.Model.IsShared(type))
                throw new InvalidOperationException(ProxiesStrings.EntityTypeNotFoundShared(type.ShortDisplayName()));

            throw new InvalidOperationException($"Cannot create a proxy for '{type.ShortDisplayName()}': it is not an entity type of the model.");
        }

        return CreateProxy(context, entityType, constructorArguments);
    }

    public virtual Type CreateProxyType(IEntityType entityType)
        => _generator.ProxyBuilder.CreateClassProxyType(
            entityType.ClrType,
            GetInterfacesToProxy(entityType),
            GenerationOptions);

    public virtual object CreateLazyLoadingProxy(
        DbContext context,
        IEntityType entityType,
        ILazyLoader loader,
        object[] constructorArguments)
    {
        EnsureProxiesEnabled(context);

        return _generator.CreateClassProxy(
            entityType.ClrType,
            GetInterfacesToProxy(entityType),
            GenerationOptions,
            constructorArguments,
            GetInterceptors(context, entityType, new LazyLoadingInterceptor(entityType, loader)));
    }

    public virtual object CreateProxy(
        DbContext context,
        IEntityType entityType,
        object[] constructorArguments)
    {
        EnsureProxiesEnabled(context);

        if ((bool?)entityType.Model[ProxyAnnotationNames.LazyLoading] == true)
        {
            return CreateLazyLoadingProxy(
                context,
                entityType,
                context.GetService<ILazyLoader>(),
                constructorArguments);
        }

        return _generator.CreateClassProxy(
            entityType.ClrType,
            GetInterfacesToProxy(entityType),
            GenerationOptions,
            constructorArguments,
            GetInterceptors(context, entityType, lazyLoadingInterceptor: null));
    }

    private static void EnsureProxiesEnabled(DbContext context)
    {
        if (context.GetService<IDbContextOptions>().FindExtension<ProxiesOptionsExtension>() == null)
            throw new InvalidOperationException(ProxiesStrings.ProxyServicesMissing);
    }

    private static Type[] GetInterfacesToProxy(IReadOnlyEntityType entityType)
    {
        var interfacesToProxy = new List<Type>();

        if ((bool?)entityType.Model[ProxyAnnotationNames.LazyLoading] == true)
            interfacesToProxy.Add(ProxyLazyLoaderInterface);

        if ((bool?)entityType.Model[ProxyAnnotationNames.ChangeTracking] == true)
        {
            if (!NotifyPropertyChangedInterface.IsAssignableFrom(entityType.ClrType))
                interfacesToProxy.Add(NotifyPropertyChangedInterface);

            if (!NotifyPropertyChangingInterface.IsAssignableFrom(entityType.ClrType))
                interfacesToProxy.Add(NotifyPropertyChangingInterface);
        }

        return interfacesToProxy.ToArray();
    }

    private static IInterceptor[] GetInterceptors(
        DbContext context,
        IEntityType entityType,
        LazyLoadingInterceptor? lazyLoadingInterceptor)
    {
        var interceptors = new List<IInterceptor>();

        if (lazyLoadingInterceptor != null)
            interceptors.Add(lazyLoadingInterceptor);

        var extension = context.GetService<IDbContextOptions>().FindExtension<ProxyInterceptorsOptionsExtension>();
        if (extension != null)
        {
            foreach (var interceptorType in extension.InterceptorTypes)
                interceptors.Add(ProxyInterceptorFactory.Create(interceptorType, context, entityType));
        }

        if ((bool?)entityType.Model[ProxyAnnotationNames.ChangeTracking] == true)
        {
            var checkEquality = (bool?)entityType.Model[ProxyAnnotationNames.CheckEquality] == true;

            if (!NotifyPropertyChangedInterface.IsAssignableFrom(entityType.ClrType))
                interceptors.Add(new PropertyChangedInterceptor(entityType, checkEquality));

            if (!NotifyPropertyChangingInterface.IsAssignableFrom(entityType.ClrType))
                interceptors.Add(new PropertyChangingInterceptor(entityType, checkEquality));
        }

        return interceptors.ToArray();
    }

    // EF Core's hook is private: records have a compiler generated "<Clone>$" method that must not be intercepted
    private sealed class ClonelessProxyGenerationHook : AllMethodsHook
    {
        public override bool ShouldInterceptMethod(Type type, MethodInfo methodInfo)
            => methodInfo.Name != "<Clone>$"
                && base.ShouldInterceptMethod(type, methodInfo);
    }
}
