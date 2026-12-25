public interface IClaimRepository
{
    IReadOnlyList<Claim> List();
    Claim? Get(string id);
    ChangeResult UpdateStatus(
        string id,
        string status,
        int version,
        string? rejectionReason,
        string changedBy,
        bool enqueueNotification);
    ChangeResult UpdateContactAddress(string claimId, string? contactAddress);
    ChangeResult RetryNotification(string claimId, string notificationId);
    NotificationJob? TakeNextNotification();
    void UpdateNotification(
        string jobId,
        string state,
        int attemptCount,
        string? error,
        DateTimeOffset? nextAttemptAt = null);
    bool HasNotificationReceipt(string jobId);
    bool RecordNotificationReceipt(string jobId);
}
