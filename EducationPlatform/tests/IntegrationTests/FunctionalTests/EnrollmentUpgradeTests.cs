using System;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using API.Models.Common;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Enum;
using Domain.EnrollmentManagement.Aggregate;
using Domain.EnrollmentManagement.Entity;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>A student moves to the version on sale and keeps their progress on what the two versions share.</summary>
    public class EnrollmentUpgradeTests : IntegrationTestBase
    {
        public EnrollmentUpgradeTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private record Setup(Guid CourseId, Guid EnrollmentId, Guid OldChapterId, Guid OldLessonA, Guid OldLessonB, Guid OldQuiz, Guid OldVersionId);

        /// <summary>
        /// A course with chapter {A (one quiz), B}; the student finished A (quiz answered right) and B.
        /// </summary>
        private async Task<Setup> CreateCourseWithProgressAsync()
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = new Course(Guid.NewGuid(), "Upgrade", "About", 10000m, "t.jpg", "upgrade-" + Guid.NewGuid().ToString("N")[..6], "none", "learn",
                    teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                var chapter = course.AddChapter("Chapter", "Basics", 1);
                var lessonA = chapter.AddLesson("A", "o", "d", "https://example.com/a.mp4");
                var quiz = lessonA.AddQuiz("1 + 1?", null);
                quiz.AddAnswer(QuizType.SingleChoice, new[] { "2" }, new[] { "1", "2" });
                var lessonB = chapter.AddLesson("B", "o", "d", "https://example.com/b.mp4");
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);

                var enrollment = new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null);
                var chapterProgress = enrollment.CourseProgress.AddChapterProgress(chapter.ChapterID);
                var progressA = chapterProgress.AddLessonProgress(lessonA.LessonID);
                progressA.AddQuizProgress(quiz.QuizID).RegisterAttempt(true);
                progressA.MarkCompleted();
                chapterProgress.AddLessonProgress(lessonB.LessonID).MarkCompleted();
                db.Set<Enrollment>().Add(enrollment);
                await db.SaveChangesAsync();
                return new Setup(course.CourseID, enrollment.EnrollmentID, chapter.ChapterID, lessonA.LessonID, lessonB.LessonID, quiz.QuizID,
                    course.LiveVersion!.CourseVersionID);
            });
        }

        /// <summary>The teacher publishes a new version: lesson B is gone, a lesson C is new, A is renamed.</summary>
        private async Task PublishNewVersionAsync(Guid courseId)
        {
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            var draftId = (await (await teacher.PostAsync($"/api/courses/{courseId}/draft", null)).Content.ReadFromJsonAsync<ApiResponse<Guid>>())!.Data;
            async Task<Guid> DraftLesson(string title) => await ExecuteDbContextAsync(db => db.Set<Lesson>()
                .Where(l => l.Title == title && db.Set<Chapter>().Any(c => c.ChapterID == l.ChapterID && c.CourseVersionID == draftId))
                .Select(l => l.LessonID).SingleAsync());
            var draftChapter = await ExecuteDbContextAsync(db => db.Set<Chapter>().Where(c => c.CourseVersionID == draftId).Select(c => c.ChapterID).SingleAsync());

            (await teacher.DeleteAsync($"/api/courses/{courseId}/lessons/{await DraftLesson("B")}")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.PutAsJsonAsync($"/api/courses/{courseId}/lessons/{await DraftLesson("A")}",
                new { Title = "A renamed", Objectives = "o", Description = "d", VideoUrl = "https://example.com/a2.mp4" })).StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.PostAsJsonAsync($"/api/courses/{courseId}/chapters/{draftChapter}/lessons",
                new { Title = "C", Objectives = "o", Description = "d", VideoUrl = "https://example.com/c.mp4" })).StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.PostAsync($"/api/courses/{courseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = courseId, AdminNote = "ok" })).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task TheTeacher_SeesWhereStudentsStop_EvenWhenTheyAreOnAnOlderVersion()
        {
            var s = await CreateCourseWithProgressAsync();
            await PublishNewVersionAsync(s.CourseId);
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");

            using var doc = JsonDocument.Parse(await teacher.GetStringAsync($"/api/statistics/teacher/courses/{s.CourseId}/learning"));
            var data = doc.RootElement.GetProperty("data");
            data.GetProperty("enrollments").GetInt32().Should().Be(1);
            data.GetProperty("startedStudents").GetInt32().Should().Be(1);

            // The student is still on version 1, but A is the same lesson in version 2 (renamed), so the history carries over
            var lessons = data.GetProperty("chapters").EnumerateArray().SelectMany(c => c.GetProperty("lessons").EnumerateArray()).ToList();
            var renamed = lessons.Single(l => l.GetProperty("title").GetString() == "A renamed");
            renamed.GetProperty("learners").GetInt32().Should().Be(1);
            renamed.GetProperty("completed").GetInt32().Should().Be(1);
            renamed.GetProperty("completionRate").GetDecimal().Should().Be(100m);
            var quiz = renamed.GetProperty("quizzes").EnumerateArray().Single();
            quiz.GetProperty("students").GetInt32().Should().Be(1);
            quiz.GetProperty("correctRate").GetDecimal().Should().Be(100m);

            // A lesson only the new version has, and nobody reached yet
            lessons.Single(l => l.GetProperty("title").GetString() == "C").GetProperty("learners").GetInt32().Should().Be(0);
            data.GetProperty("mostAbandonedLessons").EnumerateArray().Select(l => l.GetProperty("title").GetString()).Should().NotContain("C");

            // Students cannot read it
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            (await student.GetAsync($"/api/statistics/teacher/courses/{s.CourseId}/learning")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // Nor can another teacher: the course does not exist for them
            var other = await CreateAuthenticatedClientAsync("teacher2@example.com", "Password123!");
            (await other.GetAsync($"/api/statistics/teacher/courses/{s.CourseId}/learning")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task TheTeacher_CanGoBackToAnOlderVersionThatStudentsStillUse()
        {
            var s = await CreateCourseWithProgressAsync();
            await PublishNewVersionAsync(s.CourseId);
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var first = await ExecuteDbContextAsync(db => db.Set<CourseVersion>().Where(v => v.CourseID == s.CourseId && v.Number == 1).Select(v => v.CourseVersionID).SingleAsync());

            var started = await teacher.PostAsync($"/api/courses/{s.CourseId}/draft?basedOn={first}", null);
            started.StatusCode.Should().Be(HttpStatusCode.OK, await started.Content.ReadAsStringAsync());
            var draftId = (await started.Content.ReadFromJsonAsync<ApiResponse<Guid>>())!.Data;

            // The draft is a copy of the first version: lessons A and B, not the C of the second
            var titles = await ExecuteDbContextAsync(db => db.Set<Lesson>()
                .Where(l => db.Set<Chapter>().Any(c => c.ChapterID == l.ChapterID && c.CourseVersionID == draftId))
                .Select(l => l.Title).ToListAsync());
            titles.Should().BeEquivalentTo(new[] { "A", "B" });
        }

        [Fact]
        public async Task TheStudent_MovesToTheNewVersion_KeepingProgressOnWhatIsShared()
        {
            var s = await CreateCourseWithProgressAsync();
            await PublishNewVersionAsync(s.CourseId);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            // The student in the middle of the course is told; nothing moves by itself
            (await ExecuteDbContextAsync(async db =>
            {
                var studentId = await db.Set<User>().Where(u => u.Email == "student@example.com").Select(u => u.UserID).SingleAsync();
                return await db.Set<Domain.NotificationManagement.Aggregate.Notification>()
                    .CountAsync(n => n.UserID == studentId && n.Title == "A new version of your course is available");
            })).Should().Be(1);

            // Offered, not forced: the student is still on the first version
            using (var before = JsonDocument.Parse(await student.GetStringAsync($"/api/enrollments/{s.EnrollmentId}")))
                before.RootElement.GetProperty("data").GetProperty("newerVersionAvailable").GetBoolean().Should().BeTrue();
            (await ExecuteDbContextAsync(db => db.Set<Enrollment>().Where(e => e.EnrollmentID == s.EnrollmentId).Select(e => e.CourseVersionID).SingleAsync()))
                .Should().Be(s.OldVersionId);

            // The preview says what is about to happen, and changes nothing
            using (var preview = JsonDocument.Parse(await student.GetStringAsync($"/api/enrollments/{s.EnrollmentId}/upgrade")))
            {
                var data = preview.RootElement.GetProperty("data");
                data.GetProperty("projectedCompletionRate").GetDecimal().Should().Be(50m);
                data.GetProperty("keptCompletedLessons").GetInt32().Should().Be(1);
                data.GetProperty("removedLessons").EnumerateArray().Select(l => l.GetProperty("title").GetString()).Should().Equal("B");
                data.GetProperty("removedLessons")[0].GetProperty("wasCompleted").GetBoolean().Should().BeTrue();
                data.GetProperty("newLessons").EnumerateArray().Select(l => l.GetProperty("title").GetString()).Should().Equal("C");
                data.GetProperty("lessonsToRedo").GetArrayLength().Should().Be(0);
            }
            (await ExecuteDbContextAsync(db => db.Set<Enrollment>().Where(e => e.EnrollmentID == s.EnrollmentId).Select(e => e.CourseVersionID).SingleAsync()))
                .Should().Be(s.OldVersionId);

            var upgraded = await student.PostAsync($"/api/enrollments/{s.EnrollmentId}/upgrade", null);
            upgraded.StatusCode.Should().Be(HttpStatusCode.OK, await upgraded.Content.ReadAsStringAsync());

            var state = await ExecuteDbContextAsync(async db =>
            {
                var enrollment = await db.Set<Enrollment>().AsNoTracking().SingleAsync(e => e.EnrollmentID == s.EnrollmentId);
                var newChapter = await db.Set<Chapter>().AsNoTracking().SingleAsync(c => c.CourseVersionID == enrollment.CourseVersionID);
                var newA = await db.Set<Lesson>().AsNoTracking().SingleAsync(l => l.ChapterID == newChapter.ChapterID && l.Title == "A renamed");
                var newQuiz = await db.Set<Quiz>().AsNoTracking().SingleAsync(q => q.LessonID == newA.LessonID);
                var cpId = await db.Set<CourseProgress>().Where(c => c.EnrollmentID == s.EnrollmentId).Select(c => c.CourseProgressID).SingleAsync();
                var chapterProgresses = await db.Set<ChapterProgress>().AsNoTracking().Where(c => c.CourseProgressID == cpId).ToListAsync();
                var chapterProgressIds = chapterProgresses.Select(c => c.ChapterProgressID).ToList();
                var lessonProgresses = await db.Set<LessonProgress>().AsNoTracking().Where(l => chapterProgressIds.Contains(l.ChapterProgressID)).ToListAsync();
                var lessonProgressIds = lessonProgresses.Select(l => l.LessonProgressID).ToList();
                var quizProgresses = await db.Set<QuizProgress>().AsNoTracking().Where(q => lessonProgressIds.Contains(q.LessonProgressID)).ToListAsync();
                var rate = await db.Set<CourseProgress>().AsNoTracking().Where(c => c.EnrollmentID == s.EnrollmentId).Select(c => c.CompletionRate).SingleAsync();
                return new { enrollment.CourseVersionID, newChapter, newA, newQuiz, chapterProgresses, lessonProgresses, quizProgresses, rate };
            });

            state.CourseVersionID.Should().NotBe(s.OldVersionId);
            state.chapterProgresses.Should().ContainSingle().Which.ChapterID.Should().Be(state.newChapter.ChapterID);
            // A followed to its new copy; B has no counterpart and its progress is gone
            state.lessonProgresses.Should().ContainSingle().Which.Should().Match<LessonProgress>(l => l.LessonID == state.newA.LessonID && l.IsCompleted);
            state.quizProgresses.Should().ContainSingle().Which.Should().Match<QuizProgress>(q => q.QuizID == state.newQuiz.QuizID && q.IsCorrect);
            // 1 of the 2 lessons the new version has (A renamed, C)
            state.rate.Should().Be(50m);

            // Nothing is on the first version any more
            using (var after = JsonDocument.Parse(await student.GetStringAsync($"/api/enrollments/{s.EnrollmentId}")))
                after.RootElement.GetProperty("data").GetProperty("newerVersionAvailable").GetBoolean().Should().BeFalse();
            (await student.PostAsync($"/api/enrollments/{s.EnrollmentId}/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // ... so the old version can be cleaned up without tripping over the student's progress
            var service = new CourseVersionCleanupService(null!, NullLogger<CourseVersionCleanupService>.Instance);
            (await ExecuteDbContextAsync(db => service.CleanAsync(db, Factory.Storage.Object, CancellationToken.None))).Should().BeGreaterThanOrEqualTo(1);
            (await ExecuteDbContextAsync(db => db.Set<CourseVersion>().AnyAsync(v => v.CourseVersionID == s.OldVersionId))).Should().BeFalse();
        }

        [Fact]
        public async Task AQuizWhoseWordingOnlyChanged_KeepsTheOldResult()
        {
            var s = await CreateCourseWithProgressAsync();
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            var draftId = (await (await teacher.PostAsync($"/api/courses/{s.CourseId}/draft", null)).Content.ReadFromJsonAsync<ApiResponse<Guid>>())!.Data;
            var draftQuiz = await ExecuteDbContextAsync(db => db.Set<Quiz>()
                .Where(q => db.Set<Lesson>().Any(l => l.LessonID == q.LessonID && db.Set<Chapter>().Any(c => c.ChapterID == l.ChapterID && c.CourseVersionID == draftId)))
                .Select(q => q.QuizID).SingleAsync());

            // Only the wording and the options change: the right answer is still "2"
            (await teacher.PutAsJsonAsync($"/api/courses/{s.CourseId}/quizzes/{draftQuiz}",
                new { Question = "One plus one?", Answer = new { Type = 1, CorrectAnswers = new[] { "2" }, Options = new[] { "1", "2", "3" } } }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.PostAsync($"/api/courses/{s.CourseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = s.CourseId, AdminNote = "ok" })).StatusCode.Should().Be(HttpStatusCode.OK);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            (await student.PostAsync($"/api/enrollments/{s.EnrollmentId}/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.OK);

            (await ExecuteDbContextAsync(db => db.Set<QuizProgress>().CountAsync(q => q.QuizID == draftQuiz && q.IsCorrect))).Should().Be(1);
            (await ExecuteDbContextAsync(db => db.Set<CourseProgress>().Where(c => c.EnrollmentID == s.EnrollmentId).Select(c => c.CompletionRate).SingleAsync()))
                .Should().Be(100m);
        }

        [Fact]
        public async Task AQuizWhoseRightAnswerChanged_ReopensItsLesson()
        {
            var s = await CreateCourseWithProgressAsync();
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            var draftId = (await (await teacher.PostAsync($"/api/courses/{s.CourseId}/draft", null)).Content.ReadFromJsonAsync<ApiResponse<Guid>>())!.Data;
            var draftQuiz = await ExecuteDbContextAsync(db => db.Set<Quiz>()
                .Where(q => db.Set<Lesson>().Any(l => l.LessonID == q.LessonID && db.Set<Chapter>().Any(c => c.ChapterID == l.ChapterID && c.CourseVersionID == draftId)))
                .Select(q => q.QuizID).SingleAsync());

            // The right answer is now "1"
            (await teacher.PutAsJsonAsync($"/api/courses/{s.CourseId}/quizzes/{draftQuiz}",
                new { Question = "1 + 1?", Answer = new { Type = 1, CorrectAnswers = new[] { "1" }, Options = new[] { "1", "2" } } }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.PostAsync($"/api/courses/{s.CourseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = s.CourseId, AdminNote = "ok" })).StatusCode.Should().Be(HttpStatusCode.OK);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            using (var preview = JsonDocument.Parse(await student.GetStringAsync($"/api/enrollments/{s.EnrollmentId}/upgrade")))
            {
                var data = preview.RootElement.GetProperty("data");
                data.GetProperty("lessonsToRedo").EnumerateArray().Select(l => l.GetProperty("title").GetString()).Should().Equal("A");
                data.GetProperty("keptCompletedLessons").GetInt32().Should().Be(1);
                data.GetProperty("projectedCompletionRate").GetDecimal().Should().Be(50m);
            }

            (await student.PostAsync($"/api/enrollments/{s.EnrollmentId}/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.OK);

            var state = await ExecuteDbContextAsync(async db =>
            {
                var cpId = await db.Set<CourseProgress>().Where(c => c.EnrollmentID == s.EnrollmentId).Select(c => c.CourseProgressID).SingleAsync();
                var chapterIds = await db.Set<ChapterProgress>().Where(c => c.CourseProgressID == cpId).Select(c => c.ChapterProgressID).ToListAsync();
                var lessons = await db.Set<LessonProgress>().AsNoTracking().Where(l => chapterIds.Contains(l.ChapterProgressID)).ToListAsync();
                return new
                {
                    Lessons = lessons,
                    Quizzes = await db.Set<QuizProgress>().CountAsync(q => lessons.Select(l => l.LessonProgressID).Contains(q.LessonProgressID)),
                    Rate = await db.Set<CourseProgress>().Where(c => c.CourseProgressID == cpId).Select(c => c.CompletionRate).SingleAsync(),
                };
            });
            state.Quizzes.Should().Be(0, "what the student answered belongs to the old question");
            // Lesson B has no quiz and stays finished; lesson A has to be done again
            state.Lessons.Should().HaveCount(2);
            state.Lessons.Count(l => l.IsCompleted).Should().Be(1);
            state.Rate.Should().Be(50m);
        }

        [Fact]
        public async Task StudentsWhoNeverStarted_AreMovedByTheBackgroundJob_TheOthersStayUntilTheyChoose()
        {
            var s = await CreateCourseWithProgressAsync();
            // Somebody else bought the course and never opened a lesson
            var idle = await ExecuteDbContextAsync(async db =>
            {
                var other = await db.Set<User>().FirstAsync(u => u.Email == "admin@example.com");
                var enrollment = new Enrollment(Guid.NewGuid(), other.UserID, s.CourseId, null);
                db.Set<Enrollment>().Add(enrollment);
                await db.SaveChangesAsync();
                return (enrollment.EnrollmentID, other.UserID);
            });
            await PublishNewVersionAsync(s.CourseId);

            // Only the student who is in the middle of it was told
            (await ExecuteDbContextAsync(db => db.Set<Domain.NotificationManagement.Aggregate.Notification>()
                .CountAsync(n => n.UserID == idle.UserID && n.Title == "A new version of your course is available"))).Should().Be(0);

            var service = new CourseVersionCleanupService(null!, NullLogger<CourseVersionCleanupService>.Instance);
            (await ExecuteDbContextAsync(db => service.UpgradeUntouchedAsync(db, CancellationToken.None))).Should().Be(1);

            var versions = await ExecuteDbContextAsync(db => db.Set<Enrollment>()
                .Where(e => e.CourseID == s.CourseId).ToDictionaryAsync(e => e.EnrollmentID, e => e.CourseVersionID));
            var live = await ExecuteDbContextAsync(db => db.Set<CourseVersion>()
                .Where(v => v.CourseID == s.CourseId && v.Status == CourseVersionStatus.Published).Select(v => v.CourseVersionID).SingleAsync());
            versions[idle.EnrollmentID].Should().Be(live);
            versions[s.EnrollmentId].Should().Be(s.OldVersionId);

            // Run again: nothing left to move
            (await ExecuteDbContextAsync(db => service.UpgradeUntouchedAsync(db, CancellationToken.None))).Should().Be(0);
        }

        [Fact]
        public async Task TheAdmin_SeesHowVersionsAreDoing()
        {
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            async Task<JsonElement> Stats()
            {
                using var doc = JsonDocument.Parse(await admin.GetStringAsync("/api/courses/versions/stats"));
                return doc.RootElement.GetProperty("data").Clone();
            }
            static int Count(JsonElement data, string status) =>
                data.GetProperty("versionsByStatus").TryGetProperty(status, out var n) ? n.GetInt32() : 0;

            // Other courses exist already: what matters is how the numbers move
            var before = await Stats();
            var s = await CreateCourseWithProgressAsync();
            await PublishNewVersionAsync(s.CourseId);
            var after = await Stats();

            Count(after, "Superseded").Should().Be(Count(before, "Superseded") + 1);
            Count(after, "Published").Should().Be(Count(before, "Published") + 1);
            after.GetProperty("waitingForReview").GetInt32().Should().Be(before.GetProperty("waitingForReview").GetInt32());
            after.GetProperty("approved").GetInt32().Should().Be(before.GetProperty("approved").GetInt32() + 1); // the new version: the first one was published without a review and is not counted
            after.GetProperty("rejected").GetInt32().Should().Be(before.GetProperty("rejected").GetInt32());
            after.GetProperty("averageReviewHours").GetDouble().Should().BeGreaterThanOrEqualTo(0);
            // The student has not moved yet: one more enrollment on an older version (and one on the live one is gone: the course was new)
            after.GetProperty("enrollmentsOnOlderVersion").GetInt32().Should().Be(before.GetProperty("enrollmentsOnOlderVersion").GetInt32() + 1);

            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            (await student.PostAsync($"/api/enrollments/{s.EnrollmentId}/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            var moved = await Stats();
            moved.GetProperty("enrollmentsOnOlderVersion").GetInt32().Should().Be(before.GetProperty("enrollmentsOnOlderVersion").GetInt32());
            moved.GetProperty("enrollmentsOnLiveVersion").GetInt32().Should().Be(after.GetProperty("enrollmentsOnLiveVersion").GetInt32() + 1);

            (await student.GetAsync("/api/courses/versions/stats")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task SomebodyElse_CannotMoveTheEnrollment()
        {
            var s = await CreateCourseWithProgressAsync();
            await PublishNewVersionAsync(s.CourseId);
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");

            (await teacher.PostAsync($"/api/enrollments/{s.EnrollmentId}/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await teacher.GetAsync($"/api/enrollments/{s.EnrollmentId}/upgrade")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task WithoutANewerVersion_ThereIsNothingToMoveTo()
        {
            var s = await CreateCourseWithProgressAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            (await student.GetAsync($"/api/enrollments/{s.EnrollmentId}/upgrade")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            (await student.PostAsync($"/api/enrollments/{s.EnrollmentId}/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }
}
