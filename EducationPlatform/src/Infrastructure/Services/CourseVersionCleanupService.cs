using Application.Interface;
using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Enum;
using Domain.EnrollmentManagement.Aggregate;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services
{
    /// <summary>
    /// A replaced version stays for as long as a student is still learning from it. Once nobody is pinned to it any more it is
    /// removed with its chapters, lessons, quizzes, materials and assignments, and so are the video and material files that no
    /// remaining version uses (versions copy each other's links, so a file is shared until the last version holding it goes).
    /// </summary>
    public class CourseVersionCleanupService : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromHours(24);
        private const int BatchSize = 50;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<CourseVersionCleanupService> _logger;

        public CourseVersionCleanupService(IServiceScopeFactory scopeFactory, ILogger<CourseVersionCleanupService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Let the startup migration finish and the instance warm up first
            await Task.Delay(TimeSpan.FromMinutes(3), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<EducationPlatformDBContext>();
                    var storage = scope.ServiceProvider.GetRequiredService<IStorageService>();
                    var removed = await CleanAsync(db, storage, stoppingToken);
                    if (removed > 0)
                        _logger.LogInformation("Removed {Count} course versions that no student uses any more.", removed);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Course version cleanup failed.");
                }

                await Task.Delay(Interval, stoppingToken);
            }
        }

        /// <summary>Removes unused replaced versions (one batch) and returns how many went.</summary>
        internal async Task<int> CleanAsync(EducationPlatformDBContext db, IStorageService storage, CancellationToken ct)
        {
            var unused = await db.Set<CourseVersion>()
                .Where(v => v.Status == CourseVersionStatus.Superseded
                            && !db.Set<Enrollment>().Any(e => e.CourseVersionID == v.CourseVersionID))
                .OrderBy(v => v.CreatedAt)
                .Select(v => v.CourseVersionID)
                .Take(BatchSize)
                .ToListAsync(ct);
            if (unused.Count == 0)
                return 0;

            // What these versions pointed at, read before the rows are gone
            var videos = await db.Set<Lesson>()
                .Where(l => db.Set<Chapter>().Any(c => c.ChapterID == l.ChapterID && unused.Contains(c.CourseVersionID)))
                .Select(l => l.VideoUrl)
                .ToListAsync(ct);
            var materials = await db.Set<Material>()
                .Where(m => db.Set<Lesson>().Any(l => l.LessonID == m.LessonID
                    && db.Set<Chapter>().Any(c => c.ChapterID == l.ChapterID && unused.Contains(c.CourseVersionID))))
                .Select(m => m.Url)
                .ToListAsync(ct);
            var candidates = videos.Concat(materials)
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Distinct()
                .ToList();

            // Chapters, lessons and everything under them go with the version (cascade)
            var removed = await db.Set<CourseVersion>()
                .Where(v => unused.Contains(v.CourseVersionID))
                .ExecuteDeleteAsync(ct);

            foreach (var url in candidates)
            {
                var stillUsed = await db.Set<Lesson>().AnyAsync(l => l.VideoUrl == url, ct)
                    || await db.Set<Material>().AnyAsync(m => m.Url == url, ct);
                if (stillUsed)
                    continue;

                try
                {
                    await storage.DeleteAsync(url);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not delete the file {Url} of a removed course version.", url);
                }
            }

            return removed;
        }
    }
}
