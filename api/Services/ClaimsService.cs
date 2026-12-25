using System.Net.Mail;

public sealed class ClaimsService(IClaimRepository claims) : IClaimsService
{
    private static readonly IReadOnlyDictionary<string, string[]> AllowedTransitions =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Lodged"] = ["Under Assessment", "Rejected"],
            ["Under Assessment"] = ["Awaiting Documents", "Approved", "Rejected"],
            ["Awaiting Documents"] = ["Under Assessment"],
            ["Approved"] = ["Repair in Progress", "Settled"],
            ["Repair in Progress"] = ["Settled"]
        };

    private static readonly HashSet<string> AllStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Lodged", "Under Assessment", "Awaiting Documents", "Approved",
        "Repair in Progress", "Settled", "Rejected"
    };

    public IReadOnlyList<Claim> List() => claims.List().Select(WithAllowedStatuses).ToList();

    public Claim? Get(string id)
    {
        var claim = claims.Get(id);
        return claim is null ? null : WithAllowedStatuses(claim);
    }

    public CustomerClaim? GetCustomerView(string id)
    {
        var claim = claims.Get(id);
        if (claim is null) return null;

        return new CustomerClaim(
            claim.Id,
            claim.Status,
            claim.RejectionReason,
            claim.UpdatedAt,
            claim.History.Select(history =>
                new CustomerHistory(history.ToStatus, history.ChangedAt)).ToList());
    }

    public ChangeResult ChangeStatus(
        string id,
        string requestedStatus,
        int version,
        string? rejectionReason,
        string changedBy)
    {
        var claim = claims.Get(id);
        if (claim is null) return new ChangeResult(false, "not-found");
        if (claim.Version != version) return new ChangeResult(false, "conflict");
        if (string.IsNullOrWhiteSpace(changedBy)) return new ChangeResult(false, "actor-required");

        var status = AllStatuses.FirstOrDefault(
            candidate => candidate.Equals(requestedStatus.Trim(), StringComparison.OrdinalIgnoreCase));
        if (status is null) return new ChangeResult(false, "unknown-status");

        if (claim.Status is "Settled" or "Rejected")
            return new ChangeResult(false, "terminal");
        if (!AllowedTransitions.TryGetValue(claim.Status, out var allowed)
            || !allowed.Contains(status, StringComparer.Ordinal))
            return new ChangeResult(false, "transition");
        if (status == "Rejected" && string.IsNullOrWhiteSpace(rejectionReason))
            return new ChangeResult(false, "rejection-reason");

        var notifyCustomer = RequiresNotification(claim.Status, status);
        return claims.UpdateStatus(
            id,
            status,
            version,
            status == "Rejected" ? rejectionReason?.Trim() : null,
            changedBy,
            notifyCustomer);
    }

    public ChangeResult UpdateContactAddress(string id, string? contactAddress)
    {
        var normalizedAddress = string.IsNullOrWhiteSpace(contactAddress) ? null : contactAddress.Trim();
        if (normalizedAddress is not null && !MailAddress.TryCreate(normalizedAddress, out _))
            return new ChangeResult(false, "invalid-contact");

        return claims.UpdateContactAddress(id, normalizedAddress);
    }

    public ChangeResult RetryNotification(string claimId, string notificationId)
    {
        var claim = claims.Get(claimId);
        if (claim is null) return new ChangeResult(false, "not-found");
        if (string.IsNullOrWhiteSpace(claim.ContactAddress)
            || !MailAddress.TryCreate(claim.ContactAddress, out _))
            return new ChangeResult(false, "contact-required");

        return claims.RetryNotification(claimId, notificationId);
    }

    private static bool RequiresNotification(string from, string to) =>
        to != "Awaiting Documents" && (from, to) switch
        {
            ("Lodged", "Under Assessment") => true,
            ("Lodged", "Rejected") => true,
            ("Under Assessment", "Approved") => true,
            ("Under Assessment", "Rejected") => true,
            ("Awaiting Documents", "Under Assessment") => true,
            ("Approved", "Repair in Progress") => true,
            ("Approved", "Settled") => true,
            ("Repair in Progress", "Settled") => true,
            _ => false
        };

    private static Claim WithAllowedStatuses(Claim claim)
    {
        claim.AllowedStatuses = AllowedTransitions.TryGetValue(claim.Status, out var allowed)
            ? [.. allowed]
            : [];
        return claim;
    }
}
