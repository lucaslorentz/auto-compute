using Castle.DynamicProxy;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Proxies.Internal;

/// <summary>
/// Checks that the members the AutoCompute proxy has to intercept can be intercepted. Runs once per model, the first
/// time a proxy is created, when the computeds and the members they observe are known.
/// </summary>
internal static class AutoComputeProxiesModelValidator
{
    private const string ValidatedAnnotation = "LLL.AutoCompute.EFCore.Proxies:Validated";

    public static void EnsureValid(IModel model)
        => model.GetOrAddRuntimeAnnotationValue(ValidatedAnnotation, static model => Validate(model!), model);

    private static bool Validate(IModel model)
    {
        var problems = new List<string>();

        foreach (var entityType in model.GetEntityTypes())
        {
            if (entityType.IsOwned())
                continue;

            var entityProblems = new List<string>();
            var participates = false;

            var members = entityType.GetDeclaredProperties().Cast<IPropertyBase>()
                .Concat(entityType.GetDeclaredNavigations())
                .Concat(entityType.GetDeclaredSkipNavigations());

            foreach (var member in members)
            {
                var isComputed = member.GetComputedMember() is not null;
                var isObserved = member.GetObservedMember() is not null;
                if (!isComputed && !isObserved)
                    continue;

                participates = true;

                if (member.PropertyInfo is not { } propertyInfo)
                    continue;

                // A computed is recalculated when read; what it depends on has to be seen when read (collections)
                // and when written
                if (propertyInfo.GetMethod is not { } getter || !IsOverridable(getter))
                    entityProblems.Add($"{entityType.DisplayName()}.{member.Name}: the getter must be virtual and accessible to the proxy");

                if (isObserved && propertyInfo.SetMethod is { IsPrivate: false } setter && !IsOverridable(setter))
                    entityProblems.Add($"{entityType.DisplayName()}.{member.Name}: the setter must be virtual and accessible to the proxy");
            }

            // UseChangeTrackingProxies defaults to a strategy that does not keep original values, which AutoCompute reads
            if (participates && entityType.GetChangeTrackingStrategy() == ChangeTrackingStrategy.ChangingAndChangedNotifications)
                entityProblems.Add(
                    $"{entityType.DisplayName()}: the change tracking strategy ChangingAndChangedNotifications does not keep original values, " +
                    "which AutoCompute needs: call modelBuilder.HasChangeTrackingStrategy(ChangeTrackingStrategy.ChangingAndChangedNotificationsWithOriginalValues)");

            if (entityProblems.Count > 0 && entityType.ClrType.IsSealed)
                entityProblems.Add($"{entityType.DisplayName()}: the class is sealed, so it cannot be proxied");

            problems.AddRange(entityProblems);
        }

        if (problems.Count > 0)
            throw new InvalidOperationException(
                "UseAutoComputeProxies cannot be used with this model: " + string.Join("; ", problems) + ".");

        return true;
    }

    private static bool IsOverridable(System.Reflection.MethodInfo method) => method.IsVirtual && !method.IsFinal && ProxyUtil.IsAccessible(method);
}
