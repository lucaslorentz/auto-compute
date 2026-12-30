namespace LLL.AutoCompute.EFCore;

/// <summary>Result of fixing one page of inconsistent entities. <see cref="NextPageToken"/> is null when there is nothing left.</summary>
public class ConsistencyFixPage(int fixedCount, string? nextPageToken)
{
    public int FixedCount => fixedCount;
    public string? NextPageToken => nextPageToken;
}
