using LLL.AutoCompute.EFCore.Internal;
using LLL.AutoCompute.EFCore.Metadata.Internal;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LLL.AutoCompute.EFCore.Proxies.Internal;

/// <summary>
/// The accessors of an entity type the AutoCompute interceptor acts on, each with what to do: those of computed
/// properties, of collections computeds depend on, and of members computeds depend on. Every other call goes straight
/// through. Built once per entity type, when its first proxy is created, and kept in the model.
/// </summary>
public sealed class InterceptedAccessors
{
    private const string Annotation = "LLL.AutoCompute.EFCore.Proxies:InterceptedAccessors";

    private readonly Dictionary<string, InterceptedAccessor> _accessors;

    private InterceptedAccessors(Dictionary<string, InterceptedAccessor> accessors) => _accessors = accessors;

    public static InterceptedAccessors For(IEntityType entityType)
        => entityType.GetOrAddRuntimeAnnotationValue(Annotation, static entityType => Build(entityType!), entityType);

    /// <summary>The accessor named <paramref name="methodName"/> (<c>get_X</c>, <c>set_X</c>), if it is intercepted.</summary>
    public bool TryGet(string methodName, out InterceptedAccessor accessor)
        => _accessors.TryGetValue(methodName, out accessor);

    private static InterceptedAccessors Build(IEntityType entityType)
    {
        var accessors = new Dictionary<string, InterceptedAccessor>(StringComparer.Ordinal);

        var members = entityType.GetProperties().Cast<IPropertyBase>()
            .Concat(entityType.GetNavigations())
            .Concat(entityType.GetSkipNavigations());

        foreach (var member in members)
        {
            if (member.PropertyInfo is not { } propertyInfo)
                continue;

            var computed = member.GetComputedMember();
            var observed = member.GetObservedMember();
            var watchedCollection = observed as EFCoreObservedNavigation is { Member.IsCollection: true } collection ? collection : null;

            // Reading: a computed is recalculated first, a collection that computeds depend on starts being watched
            if (propertyInfo.GetMethod is { } getter && (computed is not null || watchedCollection is not null))
                accessors[getter.Name] = new InterceptedAccessor(computed, watchedCollection, null);

            // Writing: what depends on the member becomes stale
            if (observed is not null && propertyInfo.SetMethod is { } setter)
                accessors[setter.Name] = new InterceptedAccessor(null, null, observed);
        }

        return new InterceptedAccessors(accessors);
    }
}

/// <summary>What to do for one accessor: a getter has a computed and/or a watched collection, a setter a written member.</summary>
public readonly record struct InterceptedAccessor(
    ComputedMember? Computed,
    EFCoreObservedNavigation? WatchedCollection,
    EFCoreObservedMember? WrittenMember);
