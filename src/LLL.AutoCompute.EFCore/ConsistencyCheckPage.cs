namespace LLL.AutoCompute.EFCore;

/// <summary>Result of checking one page. <see cref="NextPageToken"/> is null when there is nothing left.</summary>
public class ConsistencyCheckPage(int checkedCount, int inconsistentCount, string? nextPageToken)
{
    public int CheckedCount => checkedCount;
    public int InconsistentCount => inconsistentCount;
    public string? NextPageToken => nextPageToken;
}
