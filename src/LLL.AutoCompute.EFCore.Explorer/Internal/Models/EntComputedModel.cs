namespace LLL.AutoCompute.EFCore.Explorer.Internal.Models;

public class EntComputedModel
{
    public required string Name { get; set; }
    public required string Entity { get; set; }
    public required string Member { get; set; }
    public required string Expression { get; set; }
    public required ExpressionPartModel RawExpression { get; set; }
    public required EntObservedMemberModel[]? Dependencies { get; set; }
    public required EntObservedMemberModel[]? AllEntitiesDependencies { get; set; }
    public required EntObservedMemberModel[]? LoadedEntitiesDependencies { get; set; }
}
