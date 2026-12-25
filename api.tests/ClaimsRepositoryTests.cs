using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace api.tests;

public sealed class ClaimsRepositoryTests
{
    [Fact]
    public void Notification_queue_is_durable_claimed_once_and_retriable_after_contact_is_fixed()
    {
        var contentRoot = Path.Combine(Path.GetTempPath(), $"claims-notification-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(contentRoot);

        try
        {
            var environment = new TestHostEnvironment(contentRoot);
            var repository = new ClaimsRepository(environment);
            var secondRepository = new ClaimsRepository(environment);
            var change = repository.UpdateStatus(
                "CLM-1001", "Under Assessment", 1, null, "adjuster-1", true);
            Assert.True(change.Success);

            var job = repository.TakeNextNotification();
            Assert.NotNull(job);
            Assert.Equal("Processing", job.State);
            Assert.Equal(1, job.AttemptCount);
            Assert.Null(secondRepository.TakeNextNotification());

            repository.UpdateNotification(
                job.Id, "Retrying", job.AttemptCount, "503", DateTimeOffset.UtcNow.AddMinutes(1));
            Assert.Null(secondRepository.TakeNextNotification());
            repository.UpdateNotification(
                job.Id, "Retrying", job.AttemptCount, "503", DateTimeOffset.UtcNow.AddSeconds(-1));

            var retriedJob = secondRepository.TakeNextNotification();
            Assert.NotNull(retriedJob);
            Assert.Equal(2, retriedJob.AttemptCount);
            Assert.True(repository.RecordNotificationReceipt(job.Id));
            Assert.False(repository.RecordNotificationReceipt(job.Id));
            repository.UpdateNotification(job.Id, "Sent", retriedJob.AttemptCount, null);
            Assert.Equal("Sent", repository.Get("CLM-1001")!.Notifications.Single().State);

            var noContact = repository.Get("CLM-1003")!.Notifications.Single();
            Assert.Equal("Failed", noContact.State);
            Assert.Equal(0, noContact.AttemptCount);
            Assert.Contains("No valid customer contact", noContact.Error ?? "");

            Assert.True(repository.UpdateContactAddress("CLM-1003", "samira.patel@example.test").Success);
            Assert.True(repository.RetryNotification("CLM-1003", noContact.Id).Success);
            var retry = repository.TakeNextNotification();
            Assert.NotNull(retry);
            Assert.Equal(noContact.Id, retry.Id);
            Assert.Equal("samira.patel@example.test", retry.ContactAddress);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(contentRoot, recursive: true);
        }
    }

    [Fact]
    public void Repository_migrates_existing_history_and_marks_unknown_actors_as_legacy()
    {
        var contentRoot = Path.Combine(Path.GetTempPath(), $"claims-migration-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(contentRoot);

        try
        {
            var databasePath = Path.Combine(contentRoot, "data", "claims.db");
            Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
            using (var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE Claims (
                        Id TEXT PRIMARY KEY,
                        CustomerName TEXT NOT NULL,
                        PolicyNumber TEXT NOT NULL,
                        Status TEXT NOT NULL,
                        RejectionReason TEXT NULL,
                        Version INTEGER NOT NULL,
                        UpdatedAt TEXT NOT NULL
                    );
                    CREATE TABLE History (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        ClaimId TEXT NOT NULL,
                        Status TEXT NOT NULL,
                        ChangedAt TEXT NOT NULL,
                        Reason TEXT NULL
                    );
                    INSERT INTO Claims
                        (Id, CustomerName, PolicyNumber, Status, RejectionReason, Version, UpdatedAt)
                    VALUES ('CLM-1001', 'Avery Morgan', 'POL-78421', 'Under Assessment', NULL, 2, '2026-01-02T00:00:00Z');
                    INSERT INTO History (ClaimId, Status, ChangedAt, Reason)
                    VALUES
                        ('CLM-1001', 'Lodged', '2026-01-01T00:00:00Z', NULL),
                        ('CLM-1001', 'Under Assessment', '2026-01-02T00:00:00Z', NULL);
                    """;
                command.ExecuteNonQuery();
            }

            var repository = new ClaimsRepository(new TestHostEnvironment(contentRoot));
            var history = repository.Get("CLM-1001")!.History;

            Assert.Null(history[0].FromStatus);
            Assert.Equal("legacy", history[0].ChangedBy);
            Assert.Equal("Lodged", history[1].FromStatus);
            Assert.Equal("Under Assessment", history[1].ToStatus);
            Assert.Equal("legacy", history[1].ChangedBy);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(contentRoot, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateStatus_records_one_audit_entry_and_conflicts_for_stale_concurrent_update()
    {
        var contentRoot = Path.Combine(Path.GetTempPath(), $"claims-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(contentRoot);

        try
        {
            var environment = new TestHostEnvironment(contentRoot);
            var firstRepository = new ClaimsRepository(environment);
            var secondRepository = new ClaimsRepository(environment);

            var results = await Task.WhenAll(
                Task.Run(() => firstRepository.UpdateStatus(
                    "CLM-1001", "Under Assessment", 1, null, "adjuster-1", true)),
                Task.Run(() => secondRepository.UpdateStatus(
                    "CLM-1001", "Rejected", 1, "Not covered", "adjuster-2", true)));

            Assert.Single(results, result => result.Success);
            Assert.Single(results, result => result.Reason == "conflict");

            var updatedClaim = firstRepository.Get("CLM-1001")!;
            var auditEntry = Assert.Single(updatedClaim.History, entry => entry.FromStatus == "Lodged");
            Assert.Equal(updatedClaim.Status, auditEntry.ToStatus);
            Assert.Contains(auditEntry.ChangedBy, new[] { "adjuster-1", "adjuster-2" });
            Assert.Equal(2, updatedClaim.Version);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(contentRoot, recursive: true);
        }
    }

    private sealed class TestHostEnvironment(string contentRoot) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "api.tests";
        public string ContentRootPath { get; set; } = contentRoot;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
