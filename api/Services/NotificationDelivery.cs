using System.Net.Mail;

sealed class VendorStub(IClaimRepository claims)
{
    private readonly object gate = new();
    private int calls;

    public async Task<DeliveryResult> DeliverAsync(NotificationJob job, CancellationToken cancellationToken)
    {
        if (!MailAddress.TryCreate(job.ContactAddress, out _))
            return new DeliveryResult(false, "No valid customer contact details; update contact details before retrying.", true);

        await Task.Delay(Random.Shared.Next(200, 3001), cancellationToken);
        if (claims.HasNotificationReceipt(job.Id))
            return new DeliveryResult(true, null);

        lock (gate)
        {
            calls++;
            if (calls % 7 == 0)
                return new DeliveryResult(false, "429 Retry-After: 2", false, TimeSpan.FromSeconds(2));
            if (calls % 4 == 0)
                return new DeliveryResult(false, "503 Service Unavailable");
        }

        claims.RecordNotificationReceipt(job.Id);
        return new DeliveryResult(true, null);
    }
}

sealed record DeliveryResult(
    bool Success,
    string? Error,
    bool PermanentFailure = false,
    TimeSpan? RetryAfter = null);

sealed class NotificationWorker(
    IClaimRepository claims,
    VendorStub vendor,
    ILogger<NotificationWorker> logger) : BackgroundService
{
    private const int MaxAutomaticAttempts = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var job = claims.TakeNextNotification();
            if (job is null)
            {
                try
                {
                    await Task.Delay(1000, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                continue;
            }

            DeliveryResult result;
            try
            {
                result = await vendor.DeliverAsync(job, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpRequestException exception)
            {
                result = new DeliveryResult(false, exception.Message);
            }
            catch (TimeoutException exception)
            {
                result = new DeliveryResult(false, exception.Message);
            }

            if (result.Success)
            {
                claims.UpdateNotification(job.Id, "Sent", job.AttemptCount, null);
                continue;
            }

            var failed = result.PermanentFailure || job.AttemptCount >= MaxAutomaticAttempts;
            var attemptCount = result.PermanentFailure ? job.AttemptCount - 1 : job.AttemptCount;
            DateTimeOffset? nextAttemptAt = failed
                ? null
                : DateTimeOffset.UtcNow + (result.RetryAfter ?? BackoffFor(job.AttemptCount));
            var state = failed ? "Failed" : "Retrying";
            claims.UpdateNotification(job.Id, state, attemptCount, result.Error, nextAttemptAt);
            logger.LogWarning(
                "Notification {JobId} delivery attempt {Attempt} ended in {State}: {Error}",
                job.Id,
                attemptCount,
                state,
                result.Error);
        }
    }

    private static TimeSpan BackoffFor(int attemptCount) =>
        TimeSpan.FromSeconds(Math.Min(60, Math.Pow(2, attemptCount)));
}
