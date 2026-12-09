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
        public async Task TheStudent_MovesToTheNewVersion_KeepingProgressOnWhatIsShared()
        {
            var s = await CreateCourseWithProgressAsync();
            await PublishNewVersionAsync(s.CourseId);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            // Offered, not forced: the student is still on the first version
            using (var before = JsonDocument.Parse(await student.GetStringAsync($"/api/enrollments/{s.EnrollmentId}")))
                before.RootElement.GetProperty("data").GetProperty("newerVersionAvailable").GetBoolean().Should().BeTrue();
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
        public async Task SomebodyElse_CannotMoveTheEnrollment()
        {
            var s = await CreateCourseWithProgressAsync();
            await PublishNewVersionAsync(s.CourseId);
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");

            (await teacher.PostAsync($"/api/enrollments/{s.EnrollmentId}/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task WithoutANewerVersion_ThereIsNothingToMoveTo()
        {
            var s = await CreateCourseWithProgressAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            (await student.PostAsync($"/api/enrollments/{s.EnrollmentId}/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }
}
