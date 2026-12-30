namespace LLL.AutoCompute.EFCore.Explorer.Internal.Models;

public record ConsistencyPageRequest(
    DateTime? Since,
    string? PageToken,
    int? PageSize);

/// <summary>Without a member, every computed of the record is fixed.</summary>
public record FixRequest(string? MemberName);
