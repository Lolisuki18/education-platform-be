using Infrastructure.Persistence;
using Infrastructure.Persistence.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Services.Email
{
    public record EmailMessage(string To, string Subject, string Body);

    /// <summary>Where e-mails wait until the background sender delivers them.</summary>
    public interface IEmailOutbox
    {
        Task EnqueueAsync(EmailMessage message, CancellationToken cancellationToken = default);

        /// <summary>Stores all of them with one save and wakes the sender once.</summary>
        Task EnqueueManyAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken = default);
    }

    /// <summary>Wakes the sender as soon as something is queued instead of waiting for its next poll.</summary>
    public class EmailOutboxSignal
    {
        private readonly SemaphoreSlim _signal = new(0, int.MaxValue);

        public void Notify() => _signal.Release();

        /// <summary>Waits for a notification or for <paramref name="timeout"/>, whichever comes first.</summary>
        public async Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            await _signal.WaitAsync(timeout, cancellationToken);

            // Several notifications while busy are one piece of work: the sender reads a whole batch
            while (_signal.CurrentCount > 0 && _signal.Wait(0))
            {
            }
        }
    }

    /// <summary>
    /// Stores the message through a database context of its own. The caller's context is not used on purpose:
    /// it may hold unsaved business changes, and saving them early here would break the caller's transaction.
    /// </summary>
    public class DatabaseEmailOutbox : IEmailOutbox
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly EmailOutboxSignal _signal;
        private readonly TimeProvider _time;

        public DatabaseEmailOutbox(IServiceScopeFactory scopeFactory, EmailOutboxSignal signal, TimeProvider time)
        {
            _scopeFactory = scopeFactory;
            _signal = signal;
            _time = time;
        }

        public async Task EnqueueManyAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken = default)
        {
            if (messages.Count == 0)
                return;

            var now = _time.GetUtcNow().UtcDateTime;
            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<EducationPlatformDBContext>();
                db.OutboxEmails.AddRange(messages.Select(message => new OutboxEmail
                {
                    Id = Guid.NewGuid(),
                    ToAddress = message.To,
                    Subject = message.Subject.Length > 500 ? message.Subject[..500] : message.Subject,
                    Body = message.Body,
                    CreatedAt = now,
                    NextAttemptAt = now
                }));
                await db.SaveChangesAsync(cancellationToken);
            }

            _signal.Notify();
        }

        public async Task EnqueueAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            var now = _time.GetUtcNow().UtcDateTime;

            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<EducationPlatformDBContext>();

                db.OutboxEmails.Add(new OutboxEmail
                {
                    Id = Guid.NewGuid(),
                    ToAddress = message.To,
                    Subject = message.Subject.Length > 500 ? message.Subject[..500] : message.Subject,
                    Body = message.Body,
                    CreatedAt = now,
                    NextAttemptAt = now
                });

                await db.SaveChangesAsync(cancellationToken);
            }

            _signal.Notify();
        }
    }
}
