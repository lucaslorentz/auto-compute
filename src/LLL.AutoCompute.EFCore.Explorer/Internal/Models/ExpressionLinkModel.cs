namespace LLL.AutoCompute.EFCore.Explorer.Internal.Models;

/// <summary>A name in the text of an expression, and the computed or member it opens.</summary>
public record ExpressionLinkModel(int Start, int Length, string Id);
