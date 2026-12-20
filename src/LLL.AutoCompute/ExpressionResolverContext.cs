using System.Reflection;

namespace LLL.AutoCompute;

/// <summary>
/// What an <see cref="IExpressionResolver"/> knows about a computed property declared with an attribute: the entity,
/// the property, and the member the declaration points to (<see cref="FromMember"/>, in <see cref="FromType"/>).
/// How the member is found is up to the resolver; <see cref="FindMember"/> is the default lookup.
/// </summary>
public sealed class ExpressionResolverContext(Type entityType, PropertyInfo property, string fromMember, Type? fromType = null)
{
    private const BindingFlags AllMembers = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>The entity type the computation runs on. The resolved lambda takes it as its only parameter.</summary>
    public Type EntityType { get; } = entityType;

    /// <summary>The property that receives the computed value.</summary>
    public PropertyInfo Property { get; } = property;

    /// <summary>The name of the member that provides the computation.</summary>
    public string FromMember { get; } = fromMember;

    /// <summary>The type that declares <see cref="FromMember"/>: the one in the declaration, or else the type declaring <see cref="Property"/>.</summary>
    public Type FromType { get; } = fromType ?? property.DeclaringType!;

    /// <summary>The member returned by the last successful lookup, if any.</summary>
    public MemberInfo? FoundMember { get; private set; }

    /// <summary>
    /// The field, property or parameterless method named <see cref="FromMember"/> declared by <see cref="FromType"/>
    /// (any visibility, instance or static), or <c>null</c> when there is none, so another resolver can try.
    /// </summary>
    public MemberInfo? TryFindMember() => Lookup(out _);

    /// <summary>Same lookup as <see cref="TryFindMember"/>, but throws explaining why nothing usable was found.</summary>
    public MemberInfo FindMember()
        => Lookup(out var error) ?? throw new InvalidOperationException(error);

    private MemberInfo? Lookup(out string? error)
    {
        error = null;

        var candidates = FromType.GetMember(FromMember, AllMembers)
            .Where(m => m is FieldInfo or PropertyInfo or MethodInfo { IsSpecialName: false })
            .ToArray();

        if (candidates.Length == 0)
        {
            error = $"no method, property or field named '{FromMember}' was found on '{FromType.Name}'.";
            return null;
        }

        // A name can be overloaded: the computation is the parameterless one
        var members = candidates
            .Where(m => m is FieldInfo or PropertyInfo
                || m is MethodInfo { IsGenericMethodDefinition: false } method && method.GetParameters().Length == 0)
            .ToArray();

        if (members.Length == 0)
        {
            error = $"'{FromMember}' has no parameterless overload. The member must be parameterless and return a value.";
            return null;
        }

        var member = members[0];
        if (member is MethodInfo { ReturnType: var returnType } && returnType == typeof(void))
        {
            error = $"'{FromMember}' must return a value.";
            return null;
        }

        return FoundMember = member;
    }
}
