public interface IClaimsService
{
    IReadOnlyList<Claim> List();
    Claim? Get(string id);
    CustomerClaim? GetCustomerView(string id);
    ChangeResult ChangeStatus(string id, string status, int version, string? rejectionReason, string changedBy);
    ChangeResult UpdateContactAddress(string id, string? contactAddress);
    ChangeResult RetryNotification(string claimId, string notificationId);
}
