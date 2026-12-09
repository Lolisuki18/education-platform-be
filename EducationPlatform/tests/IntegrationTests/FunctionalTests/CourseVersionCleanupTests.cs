using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using API.Models.Common;
using Application.Interface;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Enum;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>A replaced version goes away once no student is pinned to it, and only the files nothing else uses go with it.</summary>
    public class CourseVersionCleanupTests : IntegrationTestBase
    {
        public CourseVersionCleanupTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private sealed class RecordingStorage : IStorageService
        {
            public List<string> Deleted { get; } = new();
            public Task DeleteAsync(string relativePath) { Deleted.Add(relativePath); return Task.CompletedTask; }
            public Task<string> SaveAsync(Stream file, string fileExtension, CancellationToken ct) => throw new NotSupportedException();
            public Task SaveChunkAsync(Stream chunk, string uploadId, int chunkIndex, Guid ownerId, CancellationToken ct) => throw new NotSupportedException();
            public Task<string> CompleteUploadAsync(string uploadId, string extension, Guid ownerId, CancellationToken ct) => throw new NotSupportedException();
            public Task<string> GetTranscriptFromVideoAsync(string videoRelativePath, CancellationToken ct) => throw new NotSupportedException();
            public string GetFullPath(string relativePath) => relativePath;
        }

        [Fact]
        public async Task RemovingOrReplacingInADraft_DeletesOnlyTheFilesNoVersionUsesAnyMore()
        {
            var tag = Guid.NewGuid().ToString("N")[..8];
            var sharedVideo = $"https://example.com/shared-{tag}.mp4";
            var replacedVideo = $"https://example.com/replaced-{tag}.mp4";
            var freshVideo = $"https://example.com/fresh-{tag}.mp4";
            var addedThenRemoved = $"https://example.com/added-{tag}.mp4";

            var courseId = await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var course = new Course(Guid.NewGuid(), "Orphans", "About", 10000m, "t.jpg", "orphans-" + tag, "none", "learn", teacher.UserID,
                    (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                var chapter = course.AddChapter("Chapter", "Basics", 1);
                chapter.AddLesson("Kept", "o", "d", sharedVideo);
                chapter.AddLesson("Replaced", "o", "d", replacedVideo);
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);
                await db.SaveChangesAsync();
                return course.CourseID;
            });
            var teacherClient = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var draftId = (await (await teacherClient.PostAsync($"/api/courses/{courseId}/draft", null)).Content.ReadFromJsonAsync<ApiResponse<Guid>>())!.Data;
            async Task<Guid> DraftLesson(string title) => await ExecuteDbContextAsync(db => db.Set<Lesson>()
                .Where(l => l.Title == title && db.Set<Chapter>().Any(c => c.ChapterID == l.ChapterID && c.CourseVersionID == draftId))
                .Select(l => l.LessonID).SingleAsync());

            // The draft drops a lesson whose video the live version still has: the file stays
            (await teacherClient.DeleteAsync($"/api/courses/{courseId}/lessons/{await DraftLesson("Kept")}")).StatusCode.Should().Be(HttpStatusCode.OK);
            Factory.Storage.Verify(s => s.DeleteAsync(sharedVideo), Moq.Times.Never);

            // Replacing a video in the draft: the live version still shows the old one, so it stays too
            var replaced = await DraftLesson("Replaced");
            (await teacherClient.PutAsJsonAsync($"/api/courses/{courseId}/lessons/{replaced}",
                new { Title = "Replaced", Objectives = "o", Description = "d", VideoUrl = freshVideo })).StatusCode.Should().Be(HttpStatusCode.OK);
            Factory.Storage.Verify(s => s.DeleteAsync(replacedVideo), Moq.Times.Never);

            // A video that only ever lived in the draft goes as soon as it is replaced
            (await teacherClient.PutAsJsonAsync($"/api/courses/{courseId}/lessons/{replaced}",
                new { Title = "Replaced", Objectives = "o", Description = "d", VideoUrl = addedThenRemoved })).StatusCode.Should().Be(HttpStatusCode.OK);
            Factory.Storage.Verify(s => s.DeleteAsync(freshVideo), Moq.Times.Once);

            // ... and when its lesson is removed
            (await teacherClient.DeleteAsync($"/api/courses/{courseId}/lessons/{replaced}")).StatusCode.Should().Be(HttpStatusCode.OK);
            Factory.Storage.Verify(s => s.DeleteAsync(addedThenRemoved), Moq.Times.Once);
            Factory.Storage.Verify(s => s.DeleteAsync(sharedVideo), Moq.Times.Never);
            Factory.Storage.Verify(s => s.DeleteAsync(replacedVideo), Moq.Times.Never);
        }

        [Fact]
        public async Task AnUnusedVersion_IsRemoved_WithoutTouchingFilesTheLiveVersionStillUses_AndASecondPassIsANoOp()
        {
            var tag = Guid.NewGuid().ToString("N")[..8];
            var video = $"https://example.com/stuck-{tag}.mp4";
            var courseId = await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var course = new Course(Guid.NewGuid(), "Stuck", "About", 10000m, "t.jpg", "stuck-" + tag, "none", "learn", teacher.UserID,
                    (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                course.AddChapter("Chapter", "Basics", 1).AddLesson("L", "o", "d", video);
                course.MarkAsPublished(DateTime.UtcNow);
                course.StartDraft(teacher.UserID);
                course.SubmitDraft(teacher.UserID);
                db.Set<Course>().Add(course);
                await db.SaveChangesAsync();
                return course.CourseID;
            });
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            (await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = courseId, AdminNote = "ok" })).StatusCode.Should().Be(HttpStatusCode.OK);

            var storage = new ThrowingStorage();
            var service = new CourseVersionCleanupService(null!, NullLogger<CourseVersionCleanupService>.Instance);
            await ExecuteDbContextAsync(db => service.CleanAsync(db, storage, CancellationToken.None));

            // The old version is gone; the live one is untouched
            var statuses = await ExecuteDbContextAsync(db => db.Set<CourseVersion>().Where(v => v.CourseID == courseId).Select(v => v.Status).ToListAsync());
            statuses.Should().Equal(CourseVersionStatus.Published);
            storage.Attempts.Should().BeEmpty("the live version still uses the same link");

            // A second pass has nothing to do
            (await ExecuteDbContextAsync(db => service.CleanAsync(db, storage, CancellationToken.None))).Should().Be(0);
        }

        [Fact]
        public async Task AJob_RunsOnOneInstanceAtATime_AndTheLockIsFreedAfterwards()
        {
            const long key = 7_301_999;
            var ranSecond = true;
            var ranFirst = await ExecuteDbContextAsync(first => Infrastructure.Services.JobLock.RunExclusivelyAsync(first, key, async () =>
            {
                // Another instance (another connection) cannot take the lock while the first holds it
                ranSecond = await ExecuteDbContextAsync(second =>
                    Infrastructure.Services.JobLock.RunExclusivelyAsync(second, key, () => Task.CompletedTask, CancellationToken.None));
                await Task.CompletedTask;
            }, CancellationToken.None));

            ranFirst.Should().BeTrue();
            ranSecond.Should().BeFalse();

            var again = await ExecuteDbContextAsync(db =>
                Infrastructure.Services.JobLock.RunExclusivelyAsync(db, key, () => Task.CompletedTask, CancellationToken.None));
            again.Should().BeTrue();
        }

        private sealed class DiskStorage : IStorageService
        {
            private readonly string _root;
            public DiskStorage(string root) { _root = root; }
            public List<string> Deleted { get; } = new();
            public string GetFullPath(string relativePath) => string.IsNullOrEmpty(relativePath) ? _root : Path.Combine(_root, relativePath);
            public Task DeleteAsync(string relativePath) { Deleted.Add(relativePath); File.Delete(GetFullPath(relativePath)); return Task.CompletedTask; }
            public Task<string> SaveAsync(Stream file, string fileExtension, CancellationToken ct) => throw new NotSupportedException();
            public Task SaveChunkAsync(Stream chunk, string uploadId, int chunkIndex, Guid ownerId, CancellationToken ct) => throw new NotSupportedException();
            public Task<string> CompleteUploadAsync(string uploadId, string extension, Guid ownerId, CancellationToken ct) => throw new NotSupportedException();
            public Task<string> GetTranscriptFromVideoAsync(string videoRelativePath, CancellationToken ct) => throw new NotSupportedException();
        }

        [Fact]
        public async Task OldUploadsNobodyUses_AreSwept_ButUsedRecentTranscriptAndTempFilesAreKept()
        {
            var tag = Guid.NewGuid().ToString("N")[..8];
            var root = Path.Combine(Path.GetTempPath(), "storage-sweep-" + tag);
            var old = DateTime.UtcNow.AddDays(-30);
            string Make(string relative, DateTime writtenAt)
            {
                var full = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, "x");
                File.SetLastWriteTimeUtc(full, writtenAt);
                return relative;
            }

            try
            {
                var used = Make($"videos/used-{tag}.mp4", old);
                var orphanVideo = Make($"videos/orphan-{tag}.mp4", old);
                var orphanImage = Make($"2026/06/orphan-{tag}.jpg", old);
                var recent = Make($"videos/recent-{tag}.mp4", DateTime.UtcNow);
                var transcript = Make($"videos/used-{tag}.txt", old);
                var temp = Make($"temp/{tag}/0", old);

                await ExecuteDbContextAsync(async db =>
                {
                    var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                    var course = new Course(Guid.NewGuid(), "Sweep", "About", 10000m, "t.jpg", "sweep-" + tag, "none", "learn", teacher.UserID,
                        (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                    course.AddChapter("Chapter", "Basics", 1).AddLesson("L", "o", "d", used);
                    db.Set<Course>().Add(course);
                    await db.SaveChangesAsync();
                });

                var storage = new DiskStorage(root);
                var service = new CourseVersionCleanupService(null!, NullLogger<CourseVersionCleanupService>.Instance);
                // A dry run only reports: nothing is deleted
                var wouldSweep = await ExecuteDbContextAsync(db => service.SweepUnattachedFilesAsync(db, storage, TimeSpan.FromDays(7), true, CancellationToken.None));
                wouldSweep.Should().Be(2);
                storage.Deleted.Should().BeEmpty();
                File.Exists(Path.Combine(root, "videos", $"orphan-{tag}.mp4")).Should().BeTrue();

                var swept = await ExecuteDbContextAsync(db => service.SweepUnattachedFilesAsync(db, storage, TimeSpan.FromDays(7), false, CancellationToken.None));

                swept.Should().Be(2);
                storage.Deleted.Should().BeEquivalentTo(new[] { orphanVideo, orphanImage });
                File.Exists(Path.Combine(root, "videos", $"used-{tag}.mp4")).Should().BeTrue();
                File.Exists(Path.Combine(root, "videos", $"recent-{tag}.mp4")).Should().BeTrue();
                File.Exists(Path.Combine(root, "videos", $"used-{tag}.txt")).Should().BeTrue();
                File.Exists(Path.Combine(root, "temp", tag, "0")).Should().BeTrue();
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }

        private sealed class ThrowingStorage : IStorageService
        {
            public List<string> Attempts { get; } = new();
            public Task DeleteAsync(string relativePath) { Attempts.Add(relativePath); throw new InvalidOperationException("storage is down"); }
            public Task<string> SaveAsync(Stream file, string fileExtension, CancellationToken ct) => throw new NotSupportedException();
            public Task SaveChunkAsync(Stream chunk, string uploadId, int chunkIndex, Guid ownerId, CancellationToken ct) => throw new NotSupportedException();
            public Task<string> CompleteUploadAsync(string uploadId, string extension, Guid ownerId, CancellationToken ct) => throw new NotSupportedException();
            public Task<string> GetTranscriptFromVideoAsync(string videoRelativePath, CancellationToken ct) => throw new NotSupportedException();
            public string GetFullPath(string relativePath) => relativePath;
        }

        [Fact]
        public async Task AReplacedVersion_IsKeptWhileAStudentUsesIt_AndRemovedAfterwards()
        {
            var tag = Guid.NewGuid().ToString("N")[..8];
            var sharedVideo = $"https://example.com/shared-{tag}.mp4";
            var oldVideo = $"https://example.com/old-{tag}.mp4";
            var newVideo = $"https://example.com/new-{tag}.mp4";

            var (courseId, enrollmentId) = await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = new Course(Guid.NewGuid(), "Cleanup", "About", 10000m, "t.jpg", "cleanup-" + tag, "none", "learn", teacher.UserID,
                    (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                var chapter = course.AddChapter("Chapter", "Basics", 1);
                chapter.AddLesson("Changing", "o", "d", oldVideo);
                chapter.AddLesson("Staying", "o", "d", sharedVideo);
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);
                var enrollment = new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null);
                db.Set<Enrollment>().Add(enrollment);
                await db.SaveChangesAsync();
                return (course.CourseID, enrollment.EnrollmentID);
            });

            // A new version goes live with one video replaced
            var teacherClient = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            var started = await teacherClient.PostAsync($"/api/courses/{courseId}/draft", null);
            started.StatusCode.Should().Be(HttpStatusCode.OK, await started.Content.ReadAsStringAsync());
            var changingLesson = await ExecuteDbContextAsync(async db =>
            {
                var draftId = (await started.Content.ReadFromJsonAsync<ApiResponse<Guid>>())!.Data;
                return await db.Set<Lesson>()
                    .Where(l => l.Title == "Changing" && db.Set<Chapter>().Any(c => c.ChapterID == l.ChapterID && c.CourseVersionID == draftId))
                    .Select(l => l.LessonID).SingleAsync();
            });
            (await teacherClient.PutAsJsonAsync($"/api/courses/{courseId}/lessons/{changingLesson}",
                new { Title = "Changing", Objectives = "o", Description = "d", VideoUrl = newVideo })).StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacherClient.PostAsync($"/api/courses/{courseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = courseId, AdminNote = "ok" })).StatusCode.Should().Be(HttpStatusCode.OK);

            var storage = new RecordingStorage();
            var service = new CourseVersionCleanupService(null!, NullLogger<CourseVersionCleanupService>.Instance);

            // The student is still on the first version: nothing of it goes
            await ExecuteDbContextAsync(db => service.CleanAsync(db, storage, CancellationToken.None));
            (await ExecuteDbContextAsync(db => db.Set<CourseVersion>().CountAsync(v => v.CourseID == courseId))).Should().Be(2);
            storage.Deleted.Should().NotContain(oldVideo);

            // The student leaves: the first version, and only the video no other version uses, go
            await ExecuteDbContextAsync(db => db.Set<Enrollment>().Where(e => e.EnrollmentID == enrollmentId).ExecuteDeleteAsync());
            await ExecuteDbContextAsync(db => service.CleanAsync(db, storage, CancellationToken.None));

            var remaining = await ExecuteDbContextAsync(db => db.Set<CourseVersion>().Where(v => v.CourseID == courseId).Select(v => v.Status).ToListAsync());
            remaining.Should().Equal(CourseVersionStatus.Published);
            (await ExecuteDbContextAsync(db => db.Set<Chapter>().CountAsync(c => c.CourseID == courseId))).Should().Be(1);
            storage.Deleted.Should().Contain(oldVideo).And.NotContain(sharedVideo).And.NotContain(newVideo);
        }
    }
}
