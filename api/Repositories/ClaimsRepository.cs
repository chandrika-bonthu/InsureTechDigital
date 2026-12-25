using Microsoft.Data.Sqlite;

public sealed class ClaimsRepository : IClaimRepository
{
    private readonly object gate = new();
    private readonly string connectionString;

    public ClaimsRepository(IHostEnvironment environment)
    {
        var dataDirectory = Path.Combine(environment.ContentRootPath, "data");
        Directory.CreateDirectory(dataDirectory);
        var databasePath = Path.Combine(dataDirectory, "claims.db");
        connectionString = $"Data Source={databasePath}";
        Initialize();
    }

    private SqliteConnection Open() => new(connectionString);

    private void Initialize()
    {
        lock (gate)
        {
            using var connection = Open();
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS Claims (
                    Id TEXT PRIMARY KEY,
                    CustomerName TEXT NOT NULL,
                    PolicyNumber TEXT NOT NULL,
                    ContactAddress TEXT NULL,
                    Status TEXT NOT NULL,
                    RejectionReason TEXT NULL,
                    Version INTEGER NOT NULL,
                    UpdatedAt TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS History (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    ClaimId TEXT NOT NULL,
                    Status TEXT NOT NULL,
                    ChangedAt TEXT NOT NULL,
                    Reason TEXT NULL,
                    FromStatus TEXT NULL,
                    ChangedBy TEXT NOT NULL DEFAULT 'legacy',
                    FOREIGN KEY(ClaimId) REFERENCES Claims(Id)
                );
                CREATE TABLE IF NOT EXISTS Notifications (
                    Id TEXT PRIMARY KEY,
                    ClaimId TEXT NOT NULL,
                    Transition TEXT NOT NULL,
                    Status TEXT NOT NULL,
                    QueuedAt TEXT NOT NULL,
                    State TEXT NOT NULL,
                    AttemptCount INTEGER NOT NULL,
                    DeliveredAt TEXT NULL,
                    NextAttemptAt TEXT NULL,
                    LeaseUntil TEXT NULL,
                    Error TEXT NULL,
                    FOREIGN KEY(ClaimId) REFERENCES Claims(Id)
                );
                CREATE TABLE IF NOT EXISTS NotificationReceipts (
                    NotificationId TEXT PRIMARY KEY,
                    AcceptedAt TEXT NOT NULL
                );
                """;
            command.ExecuteNonQuery();
            var contactAddressAdded = EnsureColumn(connection, "Claims", "ContactAddress", "TEXT NULL");
            EnsureColumn(connection, "Notifications", "NextAttemptAt", "TEXT NULL");
            EnsureColumn(connection, "Notifications", "LeaseUntil", "TEXT NULL");
            MigrateHistoryAuditColumns(connection);
            SeedClaims(connection, contactAddressAdded);
        }
    }

    private static bool EnsureColumn(SqliteConnection connection, string table, string column, string definition)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({table});";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (reader.GetString(reader.GetOrdinal("name")).Equals(column, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        reader.Close();
        command.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
        command.ExecuteNonQuery();
        return true;
    }

    private static void MigrateHistoryAuditColumns(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(History);";
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
                columns.Add(reader.GetString(reader.GetOrdinal("name")));
        }

        if (!columns.Contains("FromStatus"))
        {
            command.CommandText = "ALTER TABLE History ADD COLUMN FromStatus TEXT NULL;";
            command.ExecuteNonQuery();
        }

        if (!columns.Contains("ChangedBy"))
        {
            command.CommandText = "ALTER TABLE History ADD COLUMN ChangedBy TEXT NOT NULL DEFAULT 'legacy';";
            command.ExecuteNonQuery();
        }

        command.CommandText = """
            UPDATE History AS current
            SET FromStatus = (
                SELECT previous.Status
                FROM History AS previous
                WHERE previous.ClaimId = current.ClaimId
                    AND (previous.ChangedAt < current.ChangedAt
                        OR (previous.ChangedAt = current.ChangedAt AND previous.Id < current.Id))
                ORDER BY previous.ChangedAt DESC, previous.Id DESC
                LIMIT 1
            )
            WHERE current.FromStatus IS NULL AND EXISTS (
                SELECT 1 FROM History AS previous
                WHERE previous.ClaimId = current.ClaimId
                    AND (previous.ChangedAt < current.ChangedAt
                        OR (previous.ChangedAt = current.ChangedAt AND previous.Id < current.Id))
            );
            """;
        command.ExecuteNonQuery();
    }

    private static void SeedClaims(SqliteConnection connection, bool backfillSeedContacts)
    {
        var now = DateTimeOffset.UtcNow;
        var seeds = new[]
        {
            new { Id = "CLM-1001", Name = "Priya N.", Policy = "POL-78421", Contact = (string?)"priya@example.test", Status = "Lodged", Version = 1,
                History = new[] { ((string?)null, "Lodged", now.AddDays(-2), (string?)null) } },
            new { Id = "CLM-1002", Name = "Marcus T.", Policy = "POL-45190", Contact = (string?)"marcus@example.test", Status = "Under Assessment", Version = 2,
                History = new[] { ((string?)null, "Lodged", now.AddDays(-5), (string?)null),
                    ((string?)"Lodged", "Under Assessment", now.AddDays(-3), (string?)null) } },
            new { Id = "CLM-1003", Name = "Elena R.", Policy = "POL-66304", Contact = (string?)null, Status = "Awaiting Documents", Version = 3,
                History = new[] { ((string?)null, "Lodged", now.AddDays(-8), (string?)null),
                    ((string?)"Lodged", "Under Assessment", now.AddDays(-6), (string?)null),
                    ((string?)"Under Assessment", "Awaiting Documents", now.AddDays(-4), (string?)null) } }
        };

        using var transaction = connection.BeginTransaction();

        // Delete existing seed data to ensure fresh seeding
        // Must delete dependent records first due to foreign key constraints
        var claimIds = new[] { "CLM-1001", "CLM-1002", "CLM-1003", "CLM-1004" };

        using var deleteNotifications = connection.CreateCommand();
        deleteNotifications.Transaction = transaction;
        deleteNotifications.CommandText = "DELETE FROM Notifications WHERE ClaimId IN ('CLM-1001', 'CLM-1002', 'CLM-1003', 'CLM-1004');";
        deleteNotifications.ExecuteNonQuery();

        using var deleteHistory = connection.CreateCommand();
        deleteHistory.Transaction = transaction;
        deleteHistory.CommandText = "DELETE FROM History WHERE ClaimId IN ('CLM-1001', 'CLM-1002', 'CLM-1003', 'CLM-1004');";
        deleteHistory.ExecuteNonQuery();

        using var deleteCommand = connection.CreateCommand();
        deleteCommand.Transaction = transaction;
        deleteCommand.CommandText = "DELETE FROM Claims WHERE Id IN ('CLM-1001', 'CLM-1002', 'CLM-1003', 'CLM-1004');";
        deleteCommand.ExecuteNonQuery();
        foreach (var seed in seeds)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO Claims
                    (Id, CustomerName, PolicyNumber, ContactAddress, Status, RejectionReason, Version, UpdatedAt)
                VALUES ($id, $name, $policy, $contact, $status, NULL, $version, $updated);
                """;
            insert.Parameters.AddWithValue("$id", seed.Id);
            insert.Parameters.AddWithValue("$name", seed.Name);
            insert.Parameters.AddWithValue("$policy", seed.Policy);
            insert.Parameters.AddWithValue("$contact", seed.Contact is null ? DBNull.Value : seed.Contact);
            insert.Parameters.AddWithValue("$status", seed.Status);
            insert.Parameters.AddWithValue("$version", seed.Version);
            insert.Parameters.AddWithValue("$updated", now.ToString("O"));
            insert.ExecuteNonQuery();

            foreach (var (fromStatus, historyStatus, changedAt, reason) in seed.History)
            {
                insert.CommandText = """
                    INSERT INTO History (ClaimId, Status, ChangedAt, Reason, FromStatus, ChangedBy)
                    SELECT $id, $status, $changed, $reason, $fromStatus, 'system-seed'
                    WHERE NOT EXISTS (
                        SELECT 1 FROM History
                        WHERE ClaimId = $id AND Status = $status
                    );
                    """;
                insert.Parameters.Clear();
                insert.Parameters.AddWithValue("$id", seed.Id);
                insert.Parameters.AddWithValue("$status", historyStatus);
                insert.Parameters.AddWithValue("$changed", changedAt.ToString("O"));
                insert.Parameters.AddWithValue("$reason", reason is null ? DBNull.Value : reason);
                insert.Parameters.AddWithValue("$fromStatus", fromStatus is null ? DBNull.Value : fromStatus);
                insert.ExecuteNonQuery();
            }
        }

        if (backfillSeedContacts)
        {
            using var backfill = connection.CreateCommand();
            backfill.Transaction = transaction;
            backfill.CommandText = """
                UPDATE Claims SET ContactAddress = CASE Id
                    WHEN 'CLM-1001' THEN 'priya@example.test'
                    WHEN 'CLM-1002' THEN 'marcus@example.test'
                END
                WHERE ContactAddress IS NULL AND Id IN ('CLM-1001', 'CLM-1002');
                """;
            backfill.ExecuteNonQuery();
        }

        using var failed = connection.CreateCommand();
        failed.Transaction = transaction;
        failed.CommandText = """
            INSERT INTO Notifications
            (Id, ClaimId, Transition, Status, QueuedAt, State, AttemptCount, DeliveredAt, Error)
            VALUES ('NTF-1003-1', 'CLM-1003', 'Under Assessment -> Awaiting Documents',
                    'Awaiting Documents', $queued, 'Failed', 0, NULL,
                    'No valid customer contact details; update contact details before retrying.');
            """;
        failed.Parameters.AddWithValue("$queued", now.AddDays(-4).ToString("O"));
        failed.ExecuteNonQuery();

        using var noContact = connection.CreateCommand();
        noContact.Transaction = transaction;
        noContact.CommandText = """
            UPDATE Notifications
            SET State = 'Failed', AttemptCount = 0, NextAttemptAt = NULL, LeaseUntil = NULL,
                DeliveredAt = NULL,
                Error = 'No valid customer contact details; update contact details before retrying.'
            WHERE Id = 'NTF-1003-1'
                AND EXISTS (SELECT 1 FROM Claims WHERE Id = 'CLM-1003' AND ContactAddress IS NULL);
            """;
        noContact.ExecuteNonQuery();
        transaction.Commit();
    }

    public IReadOnlyList<Claim> List()
    {
        lock (gate)
        {
            using var connection = Open();
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM Claims ORDER BY Id;";
            var result = new List<Claim>();
            using var reader = command.ExecuteReader();
            var ids = new List<string>();
            while (reader.Read())
            {
                var claim = ReadClaim(reader);
                result.Add(claim);
                ids.Add(claim.Id);
            }
            reader.Close();
            foreach (var claim in result)
            {
                claim.History = LoadHistory(connection, claim.Id);
                claim.Notifications = LoadNotifications(connection, claim.Id);
            }
            return result;
        }
    }

    public Claim? Get(string id)
    {
        lock (gate)
        {
            using var connection = Open();
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM Claims WHERE Id = $id;";
            command.Parameters.AddWithValue("$id", id);
            using var reader = command.ExecuteReader();
            if (!reader.Read()) return null;
            var claim = ReadClaim(reader);
            reader.Close();
            claim.History = LoadHistory(connection, id);
            claim.Notifications = LoadNotifications(connection, id);
            return claim;
        }
    }

    public ChangeResult UpdateStatus(
        string id,
        string status,
        int version,
        string? rejectionReason,
        string changedBy,
        bool enqueueNotification)
    {
        lock (gate)
        {
            using var connection = Open();
            connection.Open();
            using var transaction = connection.BeginTransaction(deferred: false);
            using var read = connection.CreateCommand();
            read.Transaction = transaction;
            read.CommandText = "SELECT Status, Version FROM Claims WHERE Id = $id;";
            read.Parameters.AddWithValue("$id", id);
            using var reader = read.ExecuteReader();
            if (!reader.Read()) return new ChangeResult(false, "not-found");
            var currentStatus = reader.GetString(0);
            var currentVersion = reader.GetInt32(1);
            reader.Close();

            if (currentVersion != version) return new ChangeResult(false, "conflict");

            var now = DateTimeOffset.UtcNow;
            var reason = status.Equals("Rejected", StringComparison.OrdinalIgnoreCase)
                ? rejectionReason?.Trim()
                : null;

            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE Claims SET Status = $status, RejectionReason = $reason,
                                  Version = Version + 1, UpdatedAt = $updated
                WHERE Id = $id AND Version = $version;
                """;
            update.Parameters.AddWithValue("$status", status);
            update.Parameters.AddWithValue("$reason", reason is null ? DBNull.Value : reason);
            update.Parameters.AddWithValue("$updated", now.ToString("O"));
            update.Parameters.AddWithValue("$id", id);
            update.Parameters.AddWithValue("$version", version);
            if (update.ExecuteNonQuery() != 1)
                return new ChangeResult(false, "conflict");

            update.CommandText = """
                INSERT INTO History
                    (ClaimId, Status, ChangedAt, Reason, FromStatus, ChangedBy)
                VALUES ($id, $status, $changed, $reason, $fromStatus, $changedBy);
                """;
            update.Parameters.Clear();
            update.Parameters.AddWithValue("$id", id);
            update.Parameters.AddWithValue("$status", status);
            update.Parameters.AddWithValue("$changed", now.ToString("O"));
            update.Parameters.AddWithValue("$reason", reason is null ? DBNull.Value : reason);
            update.Parameters.AddWithValue("$fromStatus", currentStatus);
            update.Parameters.AddWithValue("$changedBy", changedBy);
            update.ExecuteNonQuery();

            if (enqueueNotification)
            {
                update.CommandText = """
                    INSERT INTO Notifications
                    (Id, ClaimId, Transition, Status, QueuedAt, State, AttemptCount, DeliveredAt, Error)
                    VALUES ($jobId, $id, $transition, $status, $queued, 'Queued', 0, NULL, NULL);
                    """;
                update.Parameters.Clear();
                update.Parameters.AddWithValue("$jobId", $"NTF-{id}-{currentVersion + 1}");
                update.Parameters.AddWithValue("$id", id);
                update.Parameters.AddWithValue("$transition", $"{currentStatus} -> {status}");
                update.Parameters.AddWithValue("$status", status);
                update.Parameters.AddWithValue("$queued", now.ToString("O"));
                update.ExecuteNonQuery();
            }

            transaction.Commit();
            return new ChangeResult(true, null);
        }
    }

    public ChangeResult UpdateContactAddress(string claimId, string? contactAddress)
    {
        lock (gate)
        {
            using var connection = Open();
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE Claims SET ContactAddress = $address WHERE Id = $id;";
            command.Parameters.AddWithValue("$address", contactAddress is null ? DBNull.Value : contactAddress);
            command.Parameters.AddWithValue("$id", claimId);
            return command.ExecuteNonQuery() == 1
                ? new ChangeResult(true, null)
                : new ChangeResult(false, "not-found");
        }
    }

    public ChangeResult RetryNotification(string claimId, string notificationId)
    {
        lock (gate)
        {
            using var connection = Open();
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE Notifications
                SET State = 'Queued', AttemptCount = 0, Error = NULL,
                    DeliveredAt = NULL, NextAttemptAt = NULL, LeaseUntil = NULL
                WHERE Id = $notificationId AND ClaimId = $claimId AND State = 'Failed';
                """;
            command.Parameters.AddWithValue("$notificationId", notificationId);
            command.Parameters.AddWithValue("$claimId", claimId);
            if (command.ExecuteNonQuery() == 1) return new ChangeResult(true, null);

            command.CommandText = "SELECT 1 FROM Notifications WHERE Id = $notificationId AND ClaimId = $claimId;";
            return command.ExecuteScalar() is null
                ? new ChangeResult(false, "notification-not-found")
                : new ChangeResult(false, "not-retryable");
        }
    }

    public NotificationJob? TakeNextNotification()
    {
        lock (gate)
        {
            using var connection = Open();
            connection.Open();
            using var transaction = connection.BeginTransaction(deferred: false);
            var now = DateTimeOffset.UtcNow;
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT Id FROM Notifications
                WHERE (State IN ('Queued', 'Retrying')
                        AND (NextAttemptAt IS NULL OR julianday(NextAttemptAt) <= julianday($now)))
                    OR (State = 'Processing'
                        AND (LeaseUntil IS NULL OR julianday(LeaseUntil) <= julianday($now)))
                ORDER BY QueuedAt LIMIT 1;
                """;
            command.Parameters.AddWithValue("$now", now.ToString("O"));
            string? jobId;
            using (var reader = command.ExecuteReader())
                jobId = reader.Read() ? reader.GetString(0) : null;
            if (jobId is null) return null;

            command.CommandText = """
                UPDATE Notifications
                SET State = 'Processing', AttemptCount = AttemptCount + 1,
                    LeaseUntil = $leaseUntil, NextAttemptAt = NULL
                WHERE Id = $id;
                """;
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$leaseUntil", now.AddMinutes(5).ToString("O"));
            command.Parameters.AddWithValue("$id", jobId);
            command.ExecuteNonQuery();

            command.CommandText = """
                SELECT n.*, c.ContactAddress
                FROM Notifications AS n
                JOIN Claims AS c ON c.Id = n.ClaimId
                WHERE n.Id = $id;
                """;
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$id", jobId);
            NotificationJob job;
            using (var reader = command.ExecuteReader())
            {
                reader.Read();
                job = ReadNotification(reader);
            }
            transaction.Commit();
            return job;
        }
    }

    public void UpdateNotification(
        string jobId,
        string state,
        int attemptCount,
        string? error,
        DateTimeOffset? nextAttemptAt = null)
    {
        lock (gate)
        {
            using var connection = Open();
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE Notifications SET State = $state, AttemptCount = $attempt,
                    DeliveredAt = $delivered, NextAttemptAt = $nextAttemptAt,
                    LeaseUntil = NULL, Error = $error WHERE Id = $id;
                """;
            command.Parameters.AddWithValue("$state", state);
            command.Parameters.AddWithValue("$attempt", attemptCount);
            command.Parameters.AddWithValue("$delivered",
                state == "Sent" ? DateTimeOffset.UtcNow.ToString("O") : DBNull.Value);
            command.Parameters.AddWithValue("$nextAttemptAt",
                nextAttemptAt is null ? DBNull.Value : nextAttemptAt.Value.ToString("O"));
            command.Parameters.AddWithValue("$error", error is null ? DBNull.Value : error);
            command.Parameters.AddWithValue("$id", jobId);
            command.ExecuteNonQuery();
        }
    }

    public bool HasNotificationReceipt(string jobId)
    {
        using var connection = Open();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM NotificationReceipts WHERE NotificationId = $id;";
        command.Parameters.AddWithValue("$id", jobId);
        return command.ExecuteScalar() is not null;
    }

    public bool RecordNotificationReceipt(string jobId)
    {
        using var connection = Open();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR IGNORE INTO NotificationReceipts (NotificationId, AcceptedAt)
            VALUES ($id, $acceptedAt);
            """;
        command.Parameters.AddWithValue("$id", jobId);
        command.Parameters.AddWithValue("$acceptedAt", DateTimeOffset.UtcNow.ToString("O"));
        return command.ExecuteNonQuery() == 1;
    }

    private static Claim ReadClaim(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(reader.GetOrdinal("Id")),
        CustomerName = reader.GetString(reader.GetOrdinal("CustomerName")),
        PolicyNumber = reader.GetString(reader.GetOrdinal("PolicyNumber")),
        ContactAddress = reader.IsDBNull(reader.GetOrdinal("ContactAddress"))
            ? null : reader.GetString(reader.GetOrdinal("ContactAddress")),
        Status = reader.GetString(reader.GetOrdinal("Status")),
        RejectionReason = reader.IsDBNull(reader.GetOrdinal("RejectionReason"))
            ? null : reader.GetString(reader.GetOrdinal("RejectionReason")),
        Version = reader.GetInt32(reader.GetOrdinal("Version")),
        UpdatedAt = DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("UpdatedAt")))
    };

    private static List<HistoryEntry> LoadHistory(SqliteConnection connection, string id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM History WHERE ClaimId = $id ORDER BY ChangedAt;";
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        var result = new List<HistoryEntry>();
        while (reader.Read())
            result.Add(new HistoryEntry(
                reader.IsDBNull(reader.GetOrdinal("FromStatus"))
                    ? null : reader.GetString(reader.GetOrdinal("FromStatus")),
                reader.GetString(reader.GetOrdinal("Status")),
                DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("ChangedAt"))),
                reader.GetString(reader.GetOrdinal("ChangedBy")),
                reader.IsDBNull(reader.GetOrdinal("Reason")) ? null : reader.GetString(reader.GetOrdinal("Reason"))));
        return result;
    }

    private static List<NotificationJob> LoadNotifications(SqliteConnection connection, string id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT n.*, c.ContactAddress
            FROM Notifications AS n
            JOIN Claims AS c ON c.Id = n.ClaimId
            WHERE n.ClaimId = $id
            ORDER BY n.QueuedAt;
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        var result = new List<NotificationJob>();
        while (reader.Read()) result.Add(ReadNotification(reader));
        return result;
    }

    private static NotificationJob ReadNotification(SqliteDataReader reader) => new(
        reader.GetString(reader.GetOrdinal("Id")),
        reader.GetString(reader.GetOrdinal("ClaimId")),
        reader.GetString(reader.GetOrdinal("Transition")),
        reader.GetString(reader.GetOrdinal("Status")),
        DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("QueuedAt"))),
        reader.GetString(reader.GetOrdinal("State")),
        reader.GetInt32(reader.GetOrdinal("AttemptCount")),
        reader.IsDBNull(reader.GetOrdinal("DeliveredAt"))
            ? null : DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("DeliveredAt"))),
        reader.IsDBNull(reader.GetOrdinal("NextAttemptAt"))
            ? null : DateTimeOffset.Parse(reader.GetString(reader.GetOrdinal("NextAttemptAt"))),
        reader.IsDBNull(reader.GetOrdinal("ContactAddress"))
            ? null : reader.GetString(reader.GetOrdinal("ContactAddress")),
        reader.IsDBNull(reader.GetOrdinal("Error")) ? null : reader.GetString(reader.GetOrdinal("Error")));

}
