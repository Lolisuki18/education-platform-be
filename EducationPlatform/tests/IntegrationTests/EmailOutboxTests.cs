using FluentAssertions;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Outbox;
using Infrastructure.Services.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace IntegrationTests
{
    /// <summary>The e-mail outbox against a real PostgreSQL: durability, retries and one-sender-per-message.</summary>
    public class EmailOutboxTests : IntegrationTestBase
    {
        public EmailOutboxTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private EmailDispatchService CreateDispatcher(IEmailSender sender) => new(
            Factory.Services.GetRequiredService<IServiceScopeFactory>(),
            sender,
            new EmailOutboxSignal(),
            TimeProvider.System,
            NullLogger<EmailDispatchService>.Instance);

        private IEmailOutbox CreateOutbox() => new DatabaseEmailOutbox(
            Factory.Services.GetRequiredService<IServiceScopeFactory>(),
            new EmailOutboxSignal(),
            TimeProvider.System);

        private async Task<List<OutboxEmail>> AllAsync()
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<EducationPlatformDBContext>();
            return await db.OutboxEmails.AsNoTracking().OrderBy(e => e.CreatedAt).ToListAsync();
        }

        [Fact]
        public async Task AQueuedEmail_IsStoredInTheDatabase_AndSurvivesWithoutASender()
        {
            await CreateOutbox().EnqueueAsync(new EmailMessage("a@b.c", "Hello", "<p>Body</p>"));

            var stored = await AllAsync();

            stored.Should().ContainSingle();
            stored[0].ToAddress.Should().Be("a@b.c");
            stored[0].SentAt.Should().BeNull();
            stored[0].Attempts.Should().Be(0);
        }

        [Fact]
        public async Task TheDispatcher_SendsWhatIsDue_AndMarksItSent()
        {
            var outbox = CreateOutbox();
            await outbox.EnqueueAsync(new EmailMessage("a@b.c", "one", "b"));
            await outbox.EnqueueAsync(new EmailMessage("d@e.f", "two", "b"));

            var sender = new Mock<IEmailSender>();
            var sentTo = new List<string>();
            sender.Setup(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
                .Callback<EmailMessage, CancellationToken>((m, _) => sentTo.Add(m.To))
                .Returns(Task.CompletedTask);

            var handled = await CreateDispatcher(sender.Object).ProcessBatchAsync(CancellationToken.None);

            handled.Should().Be(2);
            sentTo.Should().BeEquivalentTo("a@b.c", "d@e.f");
            (await AllAsync()).Should().OnlyContain(e => e.SentAt != null && e.Attempts == 1);

            // Nothing is sent twice
            (await CreateDispatcher(sender.Object).ProcessBatchAsync(CancellationToken.None)).Should().Be(0);
            sentTo.Should().HaveCount(2);
        }

        [Fact]
        public async Task AFailedSend_IsRetriedLater_NotLost()
        {
            await CreateOutbox().EnqueueAsync(new EmailMessage("a@b.c", "s", "b"));
            var sender = new Mock<IEmailSender>();
            sender.Setup(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("smtp is down"));

            await CreateDispatcher(sender.Object).ProcessBatchAsync(CancellationToken.None);

            var stored = (await AllAsync()).Single();
            stored.SentAt.Should().BeNull();
            stored.FailedAt.Should().BeNull();
            stored.Attempts.Should().Be(1);
            stored.LastError.Should().Contain("smtp is down");
            stored.NextAttemptAt.Should().BeAfter(DateTime.UtcNow);

            // Not due yet, so the next batch leaves it alone
            (await CreateDispatcher(sender.Object).ProcessBatchAsync(CancellationToken.None)).Should().Be(0);
        }

        [Fact]
        public async Task AfterTheLastAttempt_TheMessageIsMarkedFailed_AndKept()
        {
            await CreateOutbox().EnqueueAsync(new EmailMessage("a@b.c", "s", "b"));
            using (var scope = Factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<EducationPlatformDBContext>();
                await db.OutboxEmails.ExecuteUpdateAsync(s => s.SetProperty(e => e.Attempts, OutboxEmail.MaxAttempts - 1));
            }

            var sender = new Mock<IEmailSender>();
            sender.Setup(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("still down"));

            await CreateDispatcher(sender.Object).ProcessBatchAsync(CancellationToken.None);

            var stored = (await AllAsync()).Single();
            stored.FailedAt.Should().NotBeNull();
            stored.Attempts.Should().Be(OutboxEmail.MaxAttempts);
            (await CreateDispatcher(sender.Object).ProcessBatchAsync(CancellationToken.None)).Should().Be(0);
        }

        [Fact]
        public async Task TwoDispatchersRunningTogether_NeverSendTheSameMessageTwice()
        {
            var outbox = CreateOutbox();
            for (var i = 0; i < 6; i++)
                await outbox.EnqueueAsync(new EmailMessage($"user{i}@example.com", "s", "b"));

            var sentTo = new System.Collections.Concurrent.ConcurrentBag<string>();
            var sender = new Mock<IEmailSender>();
            sender.Setup(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
                .Returns(async (EmailMessage m, CancellationToken _) =>
                {
                    sentTo.Add(m.To);
                    await Task.Delay(200);
                });

            await Task.WhenAll(
                CreateDispatcher(sender.Object).ProcessBatchAsync(CancellationToken.None),
                CreateDispatcher(sender.Object).ProcessBatchAsync(CancellationToken.None));

            sentTo.Should().OnlyHaveUniqueItems();
            sentTo.Should().HaveCount(6);
        }
    }
}
