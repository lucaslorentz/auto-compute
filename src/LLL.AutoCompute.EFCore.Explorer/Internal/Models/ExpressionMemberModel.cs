namespace LLL.AutoCompute.EFCore.Explorer.Internal.Models;

/// <summary>
/// A method or property used in an expression, with its body as written. The name, like <c>Order.Total(bool)</c>, is
/// what links point to.
/// </summary>
public record ExpressionMemberModel(string Name, ExpressionPartModel Body);
