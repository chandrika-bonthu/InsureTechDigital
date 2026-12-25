namespace api.tests;

public sealed class ClaimsServiceTests
{
    public static IEnumerable<object[]> AllowedTransitions =>
    [
        ["Lodged", "Under Assessment", "", true],
        ["Lodged", "Rejected", "Not covered", true],
        ["Under Assessment", "Awaiting Documents", "", false],
        ["Under Assessment", "Approved", "", true],
        ["Under Assessment", "Rejected", "Not covered", true],
        ["Awaiting Documents", "Under Assessment", "", true],
        ["Approved", "Repair in Progress", "", true],
        ["Approved", "Settled", "", true],
        ["Repair in Progress", "Settled", "", true]
    ];

    [Theory]
    [MemberData(nameof(AllowedTransitions))]
    public void ChangeStatus_accepts_allowed_transition_and_queues_expected_notification(
        string currentStatus,
        string targetStatus,
        string? rejectionReason,
        bool expectedNotification)
    {
        var repository = new FakeClaimRepository(currentStatus);
        var service = new ClaimsService(repository);

        var result = service.ChangeStatus("CLM-TEST", targetStatus, 1, rejectionReason, "adjuster-test");

        Assert.True(result.Success);
        Assert.NotNull(repository.LastUpdate);
        Assert.Equal(targetStatus, repository.LastUpdate.Status);
        Assert.Equal(expectedNotification, repository.LastUpdate.EnqueueNotification);
    }

    [Theory]
    [InlineData("Lodged", "Approved")]
    [InlineData("Under Assessment", "Settled")]
    [InlineData("Awaiting Documents", "Approved")]
    [InlineData("Approved", "Under Assessment")]
    [InlineData("Repair in Progress", "Approved")]
    public void ChangeStatus_rejects_disallowed_transitions(string currentStatus, string targetStatus)
    {
        var repository = new FakeClaimRepository(currentStatus);
        var service = new ClaimsService(repository);

        var result = service.ChangeStatus("CLM-TEST", targetStatus, 1, null, "adjuster-test");

        Assert.False(result.Success);
        Assert.Equal("transition", result.Reason);
        Assert.Null(repository.LastUpdate);
    }

    [Theory]
    [InlineData("Settled", "Approved")]
    [InlineData("Rejected", "Settled")]
    public void ChangeStatus_rejects_changes_from_terminal_statuses(string currentStatus, string targetStatus)
    {
        var service = new ClaimsService(new FakeClaimRepository(currentStatus));

        var result = service.ChangeStatus("CLM-TEST", targetStatus, 1, "Reason", "adjuster-test");

        Assert.False(result.Success);
        Assert.Equal("terminal", result.Reason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ChangeStatus_requires_a_nonblank_rejection_reason(string? rejectionReason)
    {
        var repository = new FakeClaimRepository("Lodged");
        var service = new ClaimsService(repository);

        var result = service.ChangeStatus("CLM-TEST", "Rejected", 1, rejectionReason, "adjuster-test");

        Assert.False(result.Success);
        Assert.Equal("rejection-reason", result.Reason);
        Assert.Null(repository.LastUpdate);
    }

    [Fact]
    public void ChangeStatus_trims_rejection_reason_before_persisting()
    {
        var repository = new FakeClaimRepository("Lodged");
        var service = new ClaimsService(repository);

        var result = service.ChangeStatus("CLM-TEST", "Rejected", 1, "  Not covered  ", "adjuster-test");

        Assert.True(result.Success);
        Assert.Equal("Not covered", repository.LastUpdate?.RejectionReason);
    }

    [Fact]
    public void ChangeStatus_returns_conflict_for_stale_version_without_writing()
    {
        var repository = new FakeClaimRepository("Lodged");
        var service = new ClaimsService(repository);

        var result = service.ChangeStatus("CLM-TEST", "Under Assessment", 2, null, "adjuster-test");

        Assert.False(result.Success);
        Assert.Equal("conflict", result.Reason);
        Assert.Null(repository.LastUpdate);
    }

    [Fact]
    public void ChangeStatus_normalizes_status_casing()
    {
        var repository = new FakeClaimRepository("Under Assessment");
        var service = new ClaimsService(repository);

        var result = service.ChangeStatus("CLM-TEST", "approved", 1, null, "adjuster-test");

        Assert.True(result.Success);
        Assert.Equal("Approved", repository.LastUpdate?.Status);
        Assert.Equal("adjuster-test", repository.LastUpdate?.ChangedBy);
    }

    [Fact]
    public void ChangeStatus_rejects_unknown_status()
    {
        var repository = new FakeClaimRepository("Lodged");
        var service = new ClaimsService(repository);

        var result = service.ChangeStatus("CLM-TEST", "In Review", 1, null, "adjuster-test");

        Assert.False(result.Success);
        Assert.Equal("unknown-status", result.Reason);
        Assert.Null(repository.LastUpdate);
    }

    [Theory]
    [InlineData("Lodged", "Under Assessment,Rejected")]
    [InlineData("Under Assessment", "Awaiting Documents,Approved,Rejected")]
    [InlineData("Awaiting Documents", "Under Assessment")]
    [InlineData("Approved", "Repair in Progress,Settled")]
    [InlineData("Repair in Progress", "Settled")]
    [InlineData("Settled", "")]
    [InlineData("Rejected", "")]
    public void Get_returns_only_valid_next_statuses(string currentStatus, string expectedStatuses)
    {
        var claim = new ClaimsService(new FakeClaimRepository(currentStatus)).Get("CLM-TEST");
        var expected = string.IsNullOrEmpty(expectedStatuses)
            ? Array.Empty<string>()
            : expectedStatuses.Split(',');

        Assert.NotNull(claim);
        Assert.Equal(expected, claim.AllowedStatuses);
    }

    [Fact]
    public void ChangeStatus_returns_not_found_for_missing_claim()
    {
        var service = new ClaimsService(new FakeClaimRepository(null));

        var result = service.ChangeStatus("missing", "Under Assessment", 1, null, "adjuster-test");

        Assert.False(result.Success);
        Assert.Equal("not-found", result.Reason);
    }

    [Fact]
    public void UpdateContactAddress_rejects_invalid_email()
    {
        var repository = new FakeClaimRepository("Lodged");
        var service = new ClaimsService(repository);

        var result = service.UpdateContactAddress("CLM-TEST", "not-an-email");

        Assert.False(result.Success);
        Assert.Equal("invalid-contact", result.Reason);
        Assert.Null(repository.Claim!.ContactAddress);
    }

    [Fact]
    public void RetryNotification_requires_a_valid_contact_address()
    {
        var repository = new FakeClaimRepository("Lodged");
        var service = new ClaimsService(repository);

        var result = service.RetryNotification("CLM-TEST", "NTF-TEST");

        Assert.False(result.Success);
        Assert.Equal("contact-required", result.Reason);
        Assert.False(repository.RetryRequested);
    }

    [Fact]
    public void GetCustomerView_omits_adjuster_only_claim_details()
    {
        var repository = new FakeClaimRepository("Approved");
        repository.Claim!.CustomerName = "Internal Customer";
        repository.Claim.PolicyNumber = "POL-SECRET";
        var service = new ClaimsService(repository);

        var result = service.GetCustomerView("CLM-TEST");
        var serialized = System.Text.Json.JsonSerializer.Serialize(result);

        Assert.NotNull(result);
        Assert.Equal("Approved", result.Status);
        Assert.Single(result.History);
        Assert.DoesNotContain("Internal Customer", serialized);
        Assert.DoesNotContain("POL-SECRET", serialized);
        Assert.DoesNotContain("notifications", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("version", serialized, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FakeClaimRepository : IClaimRepository
    {
        public FakeClaimRepository(string? status)
        {
            if (status is not null)
            {
                Claim = new Claim
                {
                    Id = "CLM-TEST",
                    Status = status,
                    Version = 1,
                    History = [new HistoryEntry(null, status, DateTimeOffset.UtcNow, "seed", null)]
                };
            }
        }

        public Claim? Claim { get; }
        public StatusUpdate? LastUpdate { get; private set; }
        public bool RetryRequested { get; private set; }

        public IReadOnlyList<Claim> List() => Claim is null ? [] : [Claim];

        public Claim? Get(string id) =>
            Claim?.Id.Equals(id, StringComparison.OrdinalIgnoreCase) == true ? Claim : null;

        public ChangeResult UpdateStatus(
            string id,
            string status,
            int version,
            string? rejectionReason,
            string changedBy,
            bool enqueueNotification)
        {
            LastUpdate = new StatusUpdate(status, rejectionReason, changedBy, enqueueNotification);
            return new ChangeResult(true, null);
        }

        public ChangeResult UpdateContactAddress(string claimId, string? contactAddress)
        {
            if (Claim is null) return new ChangeResult(false, "not-found");
            Claim.ContactAddress = contactAddress;
            return new ChangeResult(true, null);
        }

        public ChangeResult RetryNotification(string claimId, string notificationId)
        {
            RetryRequested = true;
            return new ChangeResult(true, null);
        }

        public NotificationJob? TakeNextNotification() => null;

        public void UpdateNotification(
            string jobId,
            string state,
            int attemptCount,
            string? error,
            DateTimeOffset? nextAttemptAt = null)
        {
        }

        public bool HasNotificationReceipt(string jobId) => false;

        public bool RecordNotificationReceipt(string jobId) => true;
    }

    private sealed record StatusUpdate(
        string Status,
        string? RejectionReason,
        string ChangedBy,
        bool EnqueueNotification);
}
