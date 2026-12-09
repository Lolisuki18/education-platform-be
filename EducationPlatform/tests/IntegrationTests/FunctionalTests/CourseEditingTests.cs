using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using API.Models.Common;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>The teacher changes the draft of a published course; the version on sale and the students on it stay as they are.</summary>
    public class CourseEditingTests : IntegrationTestBase
    {
        public CourseEditingTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<(Guid CourseId, Guid LiveChapterId, Guid LiveLessonId, Guid EnrollmentId)> CreatePublishedCourseAsync()
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var grade = await db.Set<Grade>().FirstAsync();
                var subject = await db.Set<Subject>().FirstAsync();
                var course = new Course(Guid.NewGuid(), "Editing", "About", 10000m, "t.jpg", "editing-" + Guid.NewGuid().ToString("N")[..6],
                    "none", "learn", teacher.UserID, grade.GradeID, subject.SubjectID, DateTime.UtcNow);
                var chapter = course.AddChapter("Original chapter", "Basics", 1);
                var lesson = chapter.AddLesson("Original lesson", "Know it", "Intro", "https://example.com/v");
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);
                var enrollment = new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null);
                db.Set<Enrollment>().Add(enrollment);
                await db.SaveChangesAsync();
                return (course.CourseID, chapter.ChapterID, lesson.LessonID, enrollment.EnrollmentID);
            });
        }

        private static async Task<Guid> IdOf(HttpResponseMessage response)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ApiResponse<Guid>>())!.Data;
        }

        private async Task<(HttpClient Teacher, Guid CourseId, Guid LiveChapterId, Guid LiveLessonId, Guid EnrollmentId, Guid DraftChapterId, Guid DraftLessonId)> StartDraftAsync()
        {
            var (courseId, liveChapter, liveLesson, enrollmentId) = await CreatePublishedCourseAsync();
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var started = await teacher.PostAsync($"/api/courses/{courseId}/draft", null);
            var draftId = await IdOf(started);
            var (draftChapter, draftLesson) = await ExecuteDbContextAsync(async db =>
            {
                var chapter = await db.Set<Chapter>().Include(c => c.Lessons).SingleAsync(c => c.CourseVersionID == draftId);
                return (chapter.ChapterID, chapter.Lessons.Single().LessonID);
            });
            return (teacher, courseId, liveChapter, liveLesson, enrollmentId, draftChapter, draftLesson);
        }

        [Fact]
        public async Task TheTeacher_BuildsOutTheDraft_AndTheLiveVersionIsUntouched()
        {
            var (teacher, courseId, liveChapter, liveLesson, enrollmentId, draftChapter, draftLesson) = await StartDraftAsync();
            var root = $"/api/courses/{courseId}";

            // Chapter, lesson
            var newChapter = await IdOf(await teacher.PostAsJsonAsync($"{root}/chapters", new { Title = "Chapter 2", Description = "More" }));
            var newLesson = await IdOf(await teacher.PostAsJsonAsync($"{root}/chapters/{newChapter}/lessons",
                new { Title = "L2", Objectives = "o", Description = "d", VideoUrl = "https://example.com/2" }));
            (await teacher.PutAsJsonAsync($"{root}/lessons/{draftLesson}",
                new { Title = "Renamed", Objectives = "o", Description = "d", VideoUrl = "https://example.com/3" })).StatusCode.Should().Be(HttpStatusCode.OK);

            // Quiz, material, assignment
            var quiz = await IdOf(await teacher.PostAsJsonAsync($"{root}/lessons/{newLesson}/quizzes",
                new { Question = "2+2?", Answer = new { Type = 1, CorrectAnswers = new[] { "4" }, Options = new[] { "3", "4" } } }));
            var material = await IdOf(await teacher.PostAsJsonAsync($"{root}/lessons/{newLesson}/materials",
                new { Name = "Notes", Description = "pdf", Url = "https://example.com/n.pdf", Type = 0 }));
            var assignment = await IdOf(await teacher.PostAsJsonAsync($"{root}/lessons/{newLesson}/assignments",
                new { Title = "Homework", Description = "do it", MaxScore = 10 }));
            (await teacher.PutAsJsonAsync($"{root}/assignments/{assignment}", new { Title = "Homework 2", Description = "do it", MaxScore = 20 }))
                .StatusCode.Should().Be(HttpStatusCode.OK);

            // Reorder chapters
            (await teacher.PutAsJsonAsync($"{root}/chapters/order", new { ChapterIDs = new[] { newChapter, draftChapter } })).StatusCode.Should().Be(HttpStatusCode.OK);

            var state = await ExecuteDbContextAsync(async db => new
            {
                Renamed = await db.Set<Lesson>().Where(l => l.LessonID == draftLesson).Select(l => l.Title).SingleAsync(),
                NewOrder = await db.Set<Chapter>().Where(c => c.ChapterID == newChapter).Select(c => c.Order).SingleAsync(),
                DraftOrder = await db.Set<Chapter>().Where(c => c.ChapterID == draftChapter).Select(c => c.Order).SingleAsync(),
                Quizzes = await db.Set<Quiz>().CountAsync(q => q.QuizID == quiz),
                Materials = await db.Set<Material>().CountAsync(m => m.MaterialID == material),
                Score = await db.Set<Assignment>().Where(a => a.AssignmentID == assignment).Select(a => a.MaxScore).SingleAsync(),
                LiveLesson = await db.Set<Lesson>().Where(l => l.LessonID == liveLesson).Select(l => l.Title).SingleAsync(),
                LiveChapters = await db.Set<Chapter>().CountAsync(c => c.ChapterID == liveChapter),
            });
            state.Renamed.Should().Be("Renamed");
            state.NewOrder.Should().Be(1);
            state.DraftOrder.Should().Be(2);
            state.Quizzes.Should().Be(1);
            state.Materials.Should().Be(1);
            state.Score.Should().Be(20);
            state.LiveLesson.Should().Be("Original lesson");

            // Removing things from the draft
            (await teacher.DeleteAsync($"{root}/quizzes/{quiz}")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.DeleteAsync($"{root}/chapters/{newChapter}")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await ExecuteDbContextAsync(db => db.Set<Lesson>().CountAsync(l => l.LessonID == newLesson))).Should().Be(0);

            // The student's version still holds its original chapter
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var json = await student.GetStringAsync($"/api/enrollments/{enrollmentId}");
            json.Should().Contain(liveChapter.ToString()).And.Contain("Original lesson");
        }

        [Fact]
        public async Task AChangeFromAnOutdatedView_IsRefused_WhileOneFromTheCurrentViewGoesThrough()
        {
            var (teacher, courseId, _, _, _, draftChapter, _) = await StartDraftAsync();
            var root = $"/api/courses/{courseId}";

            // What two open tabs both see
            var seen = await CurrentRevisionAsync(teacher, courseId);

            // Tab one changes the chapter, and learns the new revision from the ETag
            var first = new HttpRequestMessage(HttpMethod.Put, $"{root}/chapters/{draftChapter}") { Content = JsonContent.Create(new { Title = "From tab one" }) };
            first.Headers.TryAddWithoutValidation("If-Match", $"\"{seen}\"");
            var firstResponse = await teacher.SendAsync(first);
            firstResponse.StatusCode.Should().Be(HttpStatusCode.OK, await firstResponse.Content.ReadAsStringAsync());
            var now = int.Parse(firstResponse.Headers.ETag!.Tag.Trim('"'));
            now.Should().BeGreaterThan(seen);

            // Tab two still has the old view: its change is refused instead of silently overwriting tab one's
            var second = new HttpRequestMessage(HttpMethod.Put, $"{root}/chapters/{draftChapter}") { Content = JsonContent.Create(new { Title = "From tab two" }) };
            second.Headers.TryAddWithoutValidation("If-Match", seen.ToString());
            (await teacher.SendAsync(second)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await ExecuteDbContextAsync(db => db.Set<Chapter>().Where(c => c.ChapterID == draftChapter).Select(c => c.Title).SingleAsync()))
                .Should().Be("From tab one");

            // The view is current again after a reload, and the detail shows the revision
            (await CurrentRevisionAsync(teacher, courseId)).Should().Be(now);

            // Without If-Match nothing is checked
            (await teacher.PutAsJsonAsync($"{root}/chapters/{draftChapter}", new { Title = "No header" })).StatusCode.Should().Be(HttpStatusCode.OK);

            // Not a number
            var bad = new HttpRequestMessage(HttpMethod.Put, $"{root}/chapters/{draftChapter}") { Content = JsonContent.Create(new { Title = "x" }) };
            bad.Headers.TryAddWithoutValidation("If-Match", "abc");
            (await teacher.SendAsync(bad)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        private static async Task<int> CurrentRevisionAsync(HttpClient teacher, Guid courseId)
        {
            using var doc = JsonDocument.Parse(await teacher.GetStringAsync($"/api/courses/{courseId}"));
            var data = doc.RootElement.GetProperty("data");
            var viewing = data.GetProperty("viewingVersionID").GetGuid();
            return data.GetProperty("versions").EnumerateArray()
                .Single(v => v.GetProperty("courseVersionID").GetGuid() == viewing)
                .GetProperty("revision").GetInt32();
        }

        [Fact]
        public async Task ThePublishedVersion_CannotBeChanged()
        {
            var (teacher, courseId, liveChapter, liveLesson, _, _, _) = await StartDraftAsync();
            var root = $"/api/courses/{courseId}";

            (await teacher.PutAsJsonAsync($"{root}/chapters/{liveChapter}", new { Title = "Hacked" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await teacher.DeleteAsync($"{root}/lessons/{liveLesson}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ExecuteDbContextAsync(db => db.Set<Lesson>().CountAsync(l => l.LessonID == liveLesson))).Should().Be(1);
        }

        [Fact]
        public async Task WithoutADraft_NothingCanBeChanged()
        {
            var (courseId, _, _, _) = await CreatePublishedCourseAsync();
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");

            var response = await teacher.PostAsJsonAsync($"/api/courses/{courseId}/chapters", new { Title = "X" });

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task AVersionWaitingForAReview_IsFrozen()
        {
            var (teacher, courseId, _, _, _, _, _) = await StartDraftAsync();
            (await teacher.PostAsync($"/api/courses/{courseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);

            var response = await teacher.PostAsJsonAsync($"/api/courses/{courseId}/chapters", new { Title = "Late" });

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task OnlyTheOwnerTeacher_CanEdit()
        {
            var (_, courseId, _, _, _, draftChapter, _) = await StartDraftAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            (await student.PutAsJsonAsync($"/api/courses/{courseId}/chapters/{draftChapter}", new { Title = "No" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task TheThumbnail_CanBeReplaced_BeforeThePublication_AndTheOldPictureIsDeleted()
        {
            var oldThumbnail = $"old-thumb-{Guid.NewGuid():N}.jpg";
            var courseId = await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var admin = await db.Set<User>().FirstAsync(u => u.Email == "admin@example.com");
                var policy = new Policy(Guid.NewGuid(), "Quality " + Guid.NewGuid().ToString("N")[..6]);
                db.Set<Policy>().Add(policy);
                var course = new Course(Guid.NewGuid(), "Pictures", "About", 10000m, oldThumbnail, "pictures-" + Guid.NewGuid().ToString("N")[..6],
                    "none", "learn", teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                course.AddChapter("Chapter", "Basics", 1).AddLesson("L", "o", "d", "https://example.com/v");
                course.ReviewCourse(new System.Collections.Generic.List<Guid> { policy.PolicyID }, null, "no", admin.UserID);
                db.Set<Course>().Add(course);
                await db.SaveChangesAsync();
                return course.CourseID;
            });
            var teacherClient = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");

            using var form = new MultipartFormDataContent();
            var bytes = new ByteArrayContent(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0 });
            bytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
            form.Add(bytes, "file", "new.jpg");
            var response = await teacherClient.PutAsync($"/api/courses/{courseId}/thumbnail", form);

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            (await ExecuteDbContextAsync(db => db.Set<Course>().Where(c => c.CourseID == courseId).Select(c => c.ThumbnailName).SingleAsync()))
                .Should().Be("2026/06/mock-file.jpg");
            Factory.Storage.Verify(s => s.DeleteAsync(oldThumbnail), Moq.Times.Once);

            // Not an image: refused, and the picture stays
            using var bad = new MultipartFormDataContent();
            var text = new ByteArrayContent(new byte[] { 1, 2, 3, 4 });
            bad.Add(text, "file", "evil.jpg");
            (await teacherClient.PutAsync($"/api/courses/{courseId}/thumbnail", bad)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task ThePrice_CanChangeWhileTheCourseIsOnSale_ButTheDetailsCannot()
        {
            var (courseId, _, _, _) = await CreatePublishedCourseAsync();
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");

            (await teacher.PutAsJsonAsync($"/api/courses/{courseId}/price", new { Price = 25000 })).StatusCode.Should().Be(HttpStatusCode.OK);
            (await ExecuteDbContextAsync(db => db.Set<Course>().Where(c => c.CourseID == courseId).Select(c => c.Price.Amount).SingleAsync()))
                .Should().Be(25000m);

            var details = await teacher.PutAsJsonAsync($"/api/courses/{courseId}", new { Title = "Another title" });
            details.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);

            using var form = new MultipartFormDataContent();
            var bytes = new ByteArrayContent(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0 });
            bytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
            form.Add(bytes, "file", "new.jpg");
            (await teacher.PutAsync($"/api/courses/{courseId}/thumbnail", form)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }
}
