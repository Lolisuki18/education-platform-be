using Application.Features.Reminders;
using Infrastructure.Persistence;
using Mediation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services
{
    /// <summary>
    /// Sends the study and deadline reminders once a day, on one instance at a time. Off unless Reminders:Enabled is true: it mails real
    /// people, so the operator decides.
    /// </summary>
    public class StudyReminderService : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromHours(24);
        private const long LockKey = 7_301_002;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<StudyReminderService> _logger;

        public StudyReminderService(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<StudyReminderService> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_configuration.GetValue("Reminders:Enabled", false))
                return;

            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var lockScope = _scopeFactory.CreateScope();
                    var db = lockScope.ServiceProvider.GetRequiredService<EducationPlatformDBContext>();
                    await JobLock.RunExclusivelyAsync(db, LockKey, () => SendAllAsync(stoppingToken), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Study reminders failed.");
                }

                await Task.Delay(Interval, stoppingToken);
            }
        }

        private async Task SendAllAsync(CancellationToken ct)
        {
            int sent, total = 0;
            do
            {
                // A scope per batch keeps the change tracker small
                using var scope = _scopeFactory.CreateScope();
                sent = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SendStudyRemindersCommand(), ct);
                total += sent;
            } while (sent > 0 && !ct.IsCancellationRequested);

            if (total > 0)
                _logger.LogInformation("Sent {Count} study reminders.", total);

            var deadlines = 0;
            do
            {
                using var scope = _scopeFactory.CreateScope();
                sent = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SendDeadlineRemindersCommand(), ct);
                deadlines += sent;
            } while (sent > 0 && !ct.IsCancellationRequested);

            if (deadlines > 0)
                _logger.LogInformation("Sent {Count} deadline reminders.", deadlines);
        }
    }
}
