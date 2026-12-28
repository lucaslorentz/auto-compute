namespace LLL.AutoCompute.EFCore.Explorer.Models;

public record ConsistencyPageRequest(
    DateTime? Since,
    string? PageToken,
    int? PageSize);

