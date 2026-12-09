using Application.Interface;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Enum;
using Domain.EnrollmentManagement.Aggregate;
using Domain.EnrollmentManagement.Entity;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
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

        /// <summary>Key of the advisory lock that keeps the job on one instance at a time.</summary>
        internal const long LockKey = 7_301_001;


        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration? _configuration;
        private readonly ILogger<CourseVersionCleanupService> _logger;

        public CourseVersionCleanupService(IServiceScopeFactory scopeFactory, ILogger<CourseVersionCleanupService> logger, IConfiguration? configuration = null)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _configuration = configuration;
        }

        /// <summary>
        /// Storage:UnattachedSweepMode: Off, DryRun (the default: only logs what it would delete) or Delete.
        /// Storage:UnattachedSweepDays: how old an unused file must be (7 by default).
        /// </summary>
        private (string Mode, TimeSpan Age) SweepSettings()
        {
            var mode = _configuration?["Storage:UnattachedSweepMode"];
            var days = int.TryParse(_configuration?["Storage:UnattachedSweepDays"], out var d) && d > 0 ? d : 7;
            return (string.IsNullOrWhiteSpace(mode) ? "DryRun" : mode.Trim(), TimeSpan.FromDays(days));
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
                    var ran = await JobLock.RunExclusivelyAsync(db, LockKey, () => RunOnceAsync(db, storage, stoppingToken), stoppingToken);
                    if (!ran)
                        _logger.LogInformation("Course version cleanup is running on another instance; skipped.");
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

        private async Task RunOnceAsync(EducationPlatformDBContext db, IStorageService storage, CancellationToken stoppingToken)
        {
            {
                {
                    var moved = await UpgradeUntouchedAsync(db, stoppingToken);
                    if (moved > 0)
                        _logger.LogInformation("Moved {Count} students who had not started to the new version of their course.", moved);

                    var (mode, age) = SweepSettings();
                    if (!mode.Equals("Off", StringComparison.OrdinalIgnoreCase))
                    {
                        var dryRun = !mode.Equals("Delete", StringComparison.OrdinalIgnoreCase);
                        var swept = await SweepUnattachedFilesAsync(db, storage, age, dryRun, stoppingToken);
                        if (swept > 0)
                            _logger.LogInformation(dryRun
                                ? "Dry run: {Count} uploaded files that nothing uses would be deleted (set Storage:UnattachedSweepMode to Delete to do it)."
                                : "Deleted {Count} uploaded files that nothing uses.", swept);
                    }

                    var removed = await CleanAsync(db, storage, stoppingToken);
                    if (removed > 0)
                        _logger.LogInformation("Removed {Count} course versions that no student uses any more.", removed);
                }
            }
        }

        /// <summary>
        /// Students who bought a course and never started it have nothing to lose: they are moved to the version on sale, so they
        /// do not hold the old one back from being cleaned up. Returns how many were moved.
        /// </summary>
        internal async Task<int> UpgradeUntouchedAsync(EducationPlatformDBContext db, CancellationToken ct)
        {
            return await db.Set<Enrollment>()
                .Where(e => db.Set<CourseVersion>().Any(v => v.CourseVersionID == e.CourseVersionID && v.Status == CourseVersionStatus.Superseded)
                            && !db.Set<ChapterProgress>().Any(cp => db.Set<CourseProgress>()
                                .Any(c => c.CourseProgressID == cp.CourseProgressID && c.EnrollmentID == e.EnrollmentID)))
                .ExecuteUpdateAsync(s => s.SetProperty(
                    e => e.CourseVersionID,
                    e => db.Set<CourseVersion>()
                        .Where(v => v.CourseID == e.CourseID && v.Status == CourseVersionStatus.Published)
                        .Select(v => v.CourseVersionID)
                        .First()), ct);
        }

        /// <summary>
        /// Files in the local storage (videos and the year folders) that are older than <paramref name="minAge"/> and that no lesson,
        /// material, course thumbnail or complaint refers to. Transcripts (.txt) sit next to their video and are left alone, and so
        /// is the temp folder (see StorageCleanupService). Files kept elsewhere (Cloudinary) cannot be listed and are not touched.
        /// </summary>
        internal async Task<int> SweepUnattachedFilesAsync(EducationPlatformDBContext db, IStorageService storage, TimeSpan minAge, bool dryRun, CancellationToken ct)
        {
            var root = storage.GetFullPath(string.Empty);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                return 0;

            var cutoff = DateTime.UtcNow - minAge;
            var old = new List<string>();
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                var name = Path.GetFileName(dir);
                var isUploadFolder = name == "videos" || (name.Length == 4 && int.TryParse(name, out _));
                if (!isUploadFolder)
                    continue;

                old.AddRange(Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                    .Where(f => !f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && File.GetLastWriteTimeUtc(f) < cutoff)
                    .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')));
            }

            if (old.Count == 0)
                return 0;

            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var chunk in old.Chunk(500))
            {
                var paths = chunk.ToList();
                used.UnionWith(await db.Set<Lesson>().Where(l => paths.Contains(l.VideoUrl)).Select(l => l.VideoUrl).ToListAsync(ct));
                used.UnionWith(await db.Set<Material>().Where(m => paths.Contains(m.Url)).Select(m => m.Url).ToListAsync(ct));
                used.UnionWith(await db.Set<Course>().Where(c => c.ThumbnailName != null && paths.Contains(c.ThumbnailName)).Select(c => c.ThumbnailName!).ToListAsync(ct));
                used.UnionWith(await db.Set<CourseVersion>().Where(v => v.PendingThumbnailName != null && paths.Contains(v.PendingThumbnailName)).Select(v => v.PendingThumbnailName!).ToListAsync(ct));
                used.UnionWith(await db.Set<Complaint>().Where(c => c.EvidenceImagePath != null && paths.Contains(c.EvidenceImagePath)).Select(c => c.EvidenceImagePath!).ToListAsync(ct));
            }

            var deleted = 0;
            foreach (var path in old.Where(p => !used.Contains(p)))
            {
                if (dryRun)
                {
                    _logger.LogInformation("Dry run: would delete the unattached file {Path}.", path);
                    deleted++;
                    continue;
                }

                try
                {
                    await storage.DeleteAsync(path);
                    deleted++;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not delete the unattached file {Path}.", path);
                }
            }

            return deleted;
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
