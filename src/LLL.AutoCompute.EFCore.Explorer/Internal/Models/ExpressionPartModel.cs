namespace LLL.AutoCompute.EFCore.Explorer.Internal.Models;

/// <summary>
/// An expression, the names in it that open something, and the bodies of the members among them. The other links are
/// computeds, which the list of computeds already has.
/// </summary>
public record ExpressionPartModel(
    string Text, IReadOnlyList<ExpressionMemberModel> Members, IReadOnlyList<ExpressionLinkModel> Links);
