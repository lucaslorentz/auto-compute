using System.Linq.Expressions;
using System.Reflection;

namespace LLL.AutoCompute;

/// <summary>
/// Gives the body of a member as an expression, so the core does not depend on any expression generator
/// (ExpressiveSharp, Projectables, in-house ones...). Resolvers are registered by type and must behave the same for
/// every instance of a type, because EF Core shares its internal service provider by the registered types.
/// </summary>
public interface IExpressionResolver
{
    /// <summary>
    /// Returns the body of <paramref name="member"/> as it was written: a lambda taking what the member is used on,
    /// unless it is static, followed by its parameters. Other members it uses stay as they are, expanding them is up
    /// to the expression modifiers. Returns <c>null</c> when this resolver does not handle the member, so the next one
    /// is tried. Throws <see cref="InvalidOperationException"/> for a member it should handle but cannot.
    /// </summary>
    /// <remarks>
    /// The body of an overridable member is not used to compute it, since which one runs depends on the record: the
    /// computed calls the member, and an expression modifier has to expand that call.
    /// </remarks>
    /// <param name="member">A method, property or field.</param>
    /// <param name="type">The type the member is used on, which may derive from the one declaring it.</param>
    LambdaExpression? Resolve(MemberInfo member, Type type);
}
