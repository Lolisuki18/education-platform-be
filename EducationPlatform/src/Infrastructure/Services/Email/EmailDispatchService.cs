using Application.Common;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services.Email
{
    /// <summary>
    /// Delivers the e-mails waiting in the outbox. Several instances can run it at once: a batch is claimed with
    /// <c>FOR UPDATE SKIP LOCKED</c>, so each message is handled by exactly one of them. A failed message is
    /// retried later with a growing delay, and kept (not deleted) once it has run out of attempts.
    /// </summary>
    public class EmailDispatchService : BackgroundService
    {
        private const int BatchSize = 10;
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan KeepSent = TimeSpan.FromDays(7);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IEmailSender _sender;
        private readonly EmailOutboxSignal _signal;
        private readonly TimeProvider _time;
        private readonly ILogger<EmailDispatchService> _logger;
        private DateTime _lastPurge = DateTime.MinValue;

        public EmailDispatchService(
            IServiceScopeFactory scopeFactory,
            IEmailSender sender,
            EmailOutboxSignal signal,
            TimeProvider time,
            ILogger<EmailDispatchService> logger)
        {
            _scopeFactory = scopeFactory;
            _sender = sender;
            _signal = signal;
            _time = time;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Let the migration at start-up finish before the first query
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    int handled;
                    do
                    {
                        handled = await ProcessBatchAsync(stoppingToken);
                    }
                    while (handled == BatchSize && !stoppingToken.IsCancellationRequested);

                    await PurgeOldAsync(stoppingToken);
                    await _signal.WaitAsync(PollInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // The database may be restarting: keep the loop alive and try again shortly
                    _logger.LogError(ex, "The e-mail outbox could not be processed.");
                    try
                    {
                        await Task.Delay(PollInterval, stoppingToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }

        /// <summary>Sends one batch of due messages and returns how many it handled (sent or failed).</summary>
        internal async Task<int> ProcessBatchAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<EducationPlatformDBContext>();

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var now = _time.GetUtcNow().UtcDateTime;
            var batch = await db.OutboxEmails
                .FromSqlRaw(
                    "SELECT * FROM \"OutboxEmails\" WHERE \"SentAt\" IS NULL AND \"FailedAt\" IS NULL AND \"NextAttemptAt\" <= {0} " +
                    "ORDER BY \"NextAttemptAt\" LIMIT {1} FOR UPDATE SKIP LOCKED",
                    now, BatchSize)
                .ToListAsync(cancellationToken);

            foreach (var email in batch)
            {
                await DeliverAsync(email, cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return batch.Count;
        }

        private async Task DeliverAsync(OutboxEmail email, CancellationToken cancellationToken)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            email.Attempts++;

            try
            {
                await _sender.SendAsync(new EmailMessage(email.ToAddress, email.Subject, email.Body), cancellationToken);

                email.SentAt = now;
                email.LastError = null;
                PlatformMetrics.EmailsSent.Add(1, new KeyValuePair<string, object?>("result", "sent"));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Shutting down: not a delivery failure, leave the message for the next start
                email.Attempts--;
                throw;
            }
            catch (Exception ex)
            {
                email.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;

                if (email.Attempts >= OutboxEmail.MaxAttempts)
                {
                    email.FailedAt = now;
                    PlatformMetrics.EmailsSent.Add(1, new KeyValuePair<string, object?>("result", "failed"));
                    _logger.LogError(ex, "Giving up sending an e-mail to {To} after {Attempts} attempt(s).",
                        LogMask.Email(email.ToAddress), email.Attempts);
                }
                else
                {
                    email.NextAttemptAt = now + OutboxEmail.BackoffAfter(email.Attempts);
                    PlatformMetrics.EmailsSent.Add(1, new KeyValuePair<string, object?>("result", "retry"));
                    _logger.LogWarning(ex, "Sending an e-mail to {To} failed (attempt {Attempt}), retrying at {Next:u}.",
                        LogMask.Email(email.ToAddress), email.Attempts, email.NextAttemptAt);
                }
            }
        }

        /// <summary>Sent messages are only kept for a while: they contain one-time codes.</summary>
        private async Task PurgeOldAsync(CancellationToken cancellationToken)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            if (now - _lastPurge < TimeSpan.FromHours(1))
                return;

            _lastPurge = now;

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<EducationPlatformDBContext>();

            var cutoff = now - KeepSent;
            var removed = await db.OutboxEmails
                .Where(e => e.SentAt != null && e.SentAt < cutoff)
                .ExecuteDeleteAsync(cancellationToken);

            if (removed > 0)
                _logger.LogInformation("Removed {Count} sent e-mail(s) from the outbox.", removed);
        }
    }
}
