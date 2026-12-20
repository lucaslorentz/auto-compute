namespace LLL.AutoCompute.EFCore;

/// <summary>
/// Marks a stored property as automatically computed: its value is maintained on <c>SaveChanges</c> like
/// <c>ComputedProperty(...)</c> does, and reading it returns the stored value.
/// </summary>
/// <remarks>
/// A registered <see cref="IExpressionResolver"/> turns <see cref="FromMember"/> into the expression. Without any
/// registered, a <c>static</c> field, property or method of type <c>Expression&lt;Func&lt;TEntity, TProperty&gt;&gt;</c>
/// works. The fluent API wins when it also declares the property.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
public sealed class AutoComputeAttribute : Attribute
{
    /// <summary>The name of the member that provides the computation.</summary>
    public required string FromMember { get; init; }

    /// <summary>The type that declares <see cref="FromMember"/>. When <c>null</c>, the type declaring the property.</summary>
    public Type? FromType { get; init; }
}
