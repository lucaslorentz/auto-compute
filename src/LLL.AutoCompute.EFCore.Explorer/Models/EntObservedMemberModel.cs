namespace LLL.AutoCompute.EFCore.Explorer.Models;

public class EntObservedMemberModel
{
    public required string EntityName { get; set; }
    public required string MemberName { get; set; }
    public bool IsNavigation { get; set; }
}
