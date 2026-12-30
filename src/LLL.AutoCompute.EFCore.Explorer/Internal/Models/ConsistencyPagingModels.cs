namespace LLL.AutoCompute.EFCore.Explorer.Internal.Models;

public record ConsistencyPageRequest(
    DateTime? Since,
    string? PageToken,
    int? PageSize);

