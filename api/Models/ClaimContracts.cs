using System.Text.Json.Serialization;

public sealed record ApiError(string Message, object? Claim = null);

public sealed record StatusChangeRequest(string? Status, int? Version, string? RejectionReason);

public sealed record ContactUpdateRequest(string? ContactAddress);

public sealed record CustomerHistory(string Status, DateTimeOffset ChangedAt);

public sealed record CustomerClaim(
    string Id,
    string Status,
    string? RejectionReason,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<CustomerHistory> History);

public sealed record HistoryEntry(
    string? FromStatus,
    string ToStatus,
    DateTimeOffset ChangedAt,
    string ChangedBy,
    string? Reason);

public sealed record ChangeResult(bool Success, string? Reason);

public sealed record NotificationJob(
    string Id,
    string ClaimId,
    string Transition,
    string Status,
    DateTimeOffset QueuedAt,
    string State,
    int AttemptCount,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset? NextAttemptAt,
    [property: JsonIgnore]
    string? ContactAddress,
    string? Error);

public sealed record ContactDetailsResponse(string? ContactAddress);

