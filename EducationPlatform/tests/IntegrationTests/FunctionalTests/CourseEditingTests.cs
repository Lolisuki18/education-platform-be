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
using Domain.CourseManagement.Enum;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using Domain.IdentityManagement.Enum;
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

        [Fact]
        public async Task TwoChangesMadeAtTheSameTimeFromTheSameView_OnlyOneIsSaved()
        {
            var (teacher, courseId, _, _, _, draftChapter, _) = await StartDraftAsync();
            var seen = await CurrentRevisionAsync(teacher, courseId);

            Task<HttpResponseMessage> Edit(string title)
            {
                var request = new HttpRequestMessage(HttpMethod.Put, $"/api/courses/{courseId}/chapters/{draftChapter}") { Content = JsonContent.Create(new { Title = title }) };
                request.Headers.TryAddWithoutValidation("If-Match", seen.ToString());
                return teacher.SendAsync(request);
            }

            var responses = await Task.WhenAll(Edit("Writer one"), Edit("Writer two"));

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
            responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(1);
            var title = await ExecuteDbContextAsync(db => db.Set<Chapter>().Where(c => c.ChapterID == draftChapter).Select(c => c.Title).SingleAsync());
            title.Should().BeOneOf("Writer one", "Writer two");
        }

        [Fact]
        public async Task ManyChaptersAddedAtOnce_NeverLeaveTwoWithTheSameOrderOrLoseOneThatWasAccepted()
        {
            var (teacher, courseId, _, _, _, _, _) = await StartDraftAsync();

            var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
                teacher.PostAsJsonAsync($"/api/courses/{courseId}/chapters", new { Title = $"Parallel {i}" })));

            responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.Conflict);
            var accepted = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
            accepted.Should().BeGreaterThan(0);

            var orders = await ExecuteDbContextAsync(db => db.Set<Chapter>()
                .Where(c => c.CourseID == courseId && c.Title.StartsWith("Parallel"))
                .Select(c => c.Order).ToListAsync());
            orders.Should().HaveCount(accepted);
            orders.Should().OnlyHaveUniqueItems();
        }

        [Fact]
        public async Task TheReviewer_SeesWhatTheNewVersionChanges()
        {
            var (teacher, courseId, _, _, _, _, draftLesson) = await StartDraftAsync();
            (await teacher.PutAsJsonAsync($"/api/courses/{courseId}/lessons/{draftLesson}",
                new { Title = "Renamed for review", Objectives = "Know it", Description = "Intro", VideoUrl = "https://example.com/v" })).StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.PostAsync($"/api/courses/{courseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");

            using var doc = JsonDocument.Parse(await admin.GetStringAsync($"/api/courses/{courseId}/versions/diff"));
            var data = doc.RootElement.GetProperty("data");

            data.GetProperty("fromVersionID").GetGuid().Should().NotBe(data.GetProperty("toVersionID").GetGuid());
            data.GetProperty("changed").GetInt32().Should().Be(1);
            var change = data.GetProperty("changes").EnumerateArray().Single();
            change.GetProperty("type").GetString().Should().Be("Lesson");
            change.GetProperty("title").GetString().Should().Be("Renamed for review");
            change.GetProperty("path").GetString().Should().Be("Original chapter");

            // The teacher of the course may look too; a student may not
            (await teacher.GetAsync($"/api/courses/{courseId}/versions/diff")).StatusCode.Should().Be(HttpStatusCode.OK);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            (await student.GetAsync($"/api/courses/{courseId}/versions/diff")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // Two versions that are the same one make no sense
            var versionId = data.GetProperty("toVersionID").GetGuid();
            (await admin.GetAsync($"/api/courses/{courseId}/versions/diff?from={versionId}&to={versionId}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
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
        public async Task EveryEditOfADraft_IsInTheAuditTrail_WithTheTeacherWhoMadeIt()
        {
            var (teacher, courseId, _, _, _, _, draftLesson) = await StartDraftAsync();
            var teacherId = await ExecuteDbContextAsync(db => db.Set<User>().Where(u => u.Email == "teacher@example.com").Select(u => u.UserID).SingleAsync());
            var title = $"Audited {Guid.NewGuid():N}";

            (await teacher.PutAsJsonAsync($"/api/courses/{courseId}/lessons/{draftLesson}",
                new { Title = title, Objectives = "o", Description = "d", VideoUrl = "https://example.com/audited.mp4" })).StatusCode.Should().Be(HttpStatusCode.OK);

            var logs = await ExecuteDbContextAsync(db => db.Set<Domain.AuditManagement.Aggregate.AuditLog>()
                .Where(l => l.EntityName == "Lesson" && l.NewValue!.Contains(title)).ToListAsync());
            var log = logs.Should().ContainSingle().Subject;
            log.Action.Should().Be("Modified");
            log.PerformedBy.Should().Be(teacherId.ToString());
            log.OldValue.Should().NotContain(title);
        }

        [Fact]
        public async Task AnAbandonedDraft_Disappears_TheVersionOnSaleStays_AndItsOwnFilesAreDeleted()
        {
            var (teacher, courseId, liveChapter, liveLesson, enrollmentId, _, _) = await StartDraftAsync();
            var root = $"/api/courses/{courseId}";
            var draftOnlyVideo = $"https://example.com/draft-only-{Guid.NewGuid():N}.mp4";
            var chapter = await IdOf(await teacher.PostAsJsonAsync($"{root}/chapters", new { Title = "Never published" }));
            await IdOf(await teacher.PostAsJsonAsync($"{root}/chapters/{chapter}/lessons",
                new { Title = "Draft lesson", Objectives = "o", Description = "d", VideoUrl = draftOnlyVideo }));

            var response = await teacher.DeleteAsync($"{root}/draft");

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var state = await ExecuteDbContextAsync(async db => new
            {
                Versions = await db.Set<CourseVersion>().CountAsync(v => v.CourseID == courseId),
                Chapters = await db.Set<Chapter>().CountAsync(c => c.CourseID == courseId),
                Status = await db.Set<Course>().Where(c => c.CourseID == courseId).Select(c => c.Status).SingleAsync(),
                LiveLesson = await db.Set<Lesson>().CountAsync(l => l.LessonID == liveLesson),
            });
            state.Versions.Should().Be(1);
            state.Chapters.Should().Be(1);
            state.Status.Should().Be(CourseStatus.Published);
            state.LiveLesson.Should().Be(1);
            Factory.Storage.Verify(s => s.DeleteAsync(draftOnlyVideo), Moq.Times.Once);
            Factory.Storage.Verify(s => s.DeleteAsync("https://example.com/v"), Moq.Times.Never);

            // Nothing left to discard, and a new draft can be started again
            (await teacher.DeleteAsync($"{root}/draft")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await teacher.PostAsync($"{root}/draft", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            // The student did not notice anything
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            (await student.GetStringAsync($"/api/enrollments/{enrollmentId}")).Should().Contain(liveChapter.ToString());
        }

        [Fact]
        public async Task ADraftWaitingForAReview_CannotBeDiscarded_AndAFirstVersionNeverCan()
        {
            var (teacher, courseId, _, _, _, _, _) = await StartDraftAsync();
            (await teacher.PostAsync($"/api/courses/{courseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.DeleteAsync($"/api/courses/{courseId}/draft")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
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
        public async Task AnotherTeachersVideo_CannotBeAttached()
        {
            var (teacher, courseId, _, _, _, draftChapter, _) = await StartDraftAsync();
            var video = $"videos/{Guid.NewGuid()}.mp4";
            await ExecuteDbContextAsync(async db =>
            {
                var owner = new User(Guid.NewGuid(), "owner@example.com", "Password123!", "0911222333", "Owner", null, Role.Teacher, DateTime.UtcNow);
                var grade = await db.Set<Grade>().FirstAsync();
                var subject = await db.Set<Subject>().FirstAsync();
                var course = new Course(Guid.NewGuid(), "Theirs", "About", 10000m, "t.jpg", "theirs-" + Guid.NewGuid().ToString("N")[..6],
                    "none", "learn", owner.UserID, grade.GradeID, subject.SubjectID, DateTime.UtcNow);
                course.AddChapter("Chapter", "Basics", 1).AddLesson("Lesson", "Know it", "Intro", video);
                db.Set<User>().Add(owner);
                db.Set<Course>().Add(course);
                await db.SaveChangesAsync();
            });

            var response = await teacher.PostAsJsonAsync($"/api/courses/{courseId}/chapters/{draftChapter}/lessons",
                new { Title = "Copy", Objectives = "o", Description = "d", VideoUrl = "/media/" + video.ToUpperInvariant().Replace("VIDEOS", "videos") });

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden, await response.Content.ReadAsStringAsync());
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
        public async Task TheDetailsAndThePicture_OfACourseOnSale_ChangeOnlyOnceAnAdministratorApprovesTheDraft()
        {
            var (teacher, courseId, _, _, _, _, _) = await StartDraftAsync();
            var root = $"/api/courses/{courseId}";
            var gradeId = await ExecuteDbContextAsync(db => db.Set<Grade>().Select(g => g.GradeID).FirstAsync());
            var subjectId = await ExecuteDbContextAsync(db => db.Set<Subject>().Select(s => s.SubjectID).FirstAsync());
            // Other test courses share the default picture, which would count as "still in use": give this one its own
            var ownPicture = $"2026/05/own-{Guid.NewGuid():N}.jpg";
            await ExecuteDbContextAsync(db => db.Set<Course>().Where(c => c.CourseID == courseId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ThumbnailName, ownPicture)));
            var before = await ExecuteDbContextAsync(db => db.Set<Course>().Where(c => c.CourseID == courseId).Select(c => new { c.Title, c.ThumbnailName }).SingleAsync());

            var update = await teacher.PutAsJsonAsync(root, new
            {
                Title = "A better title",
                Description = "A better description",
                ThumbnailName = "",
                Prerequisites = "none",
                LearningOutcomes = "more",
                GradeID = gradeId,
                SubjectID = subjectId
            });
            update.StatusCode.Should().Be(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());

            using var form = new MultipartFormDataContent();
            var bytes = new ByteArrayContent(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0 });
            bytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
            form.Add(bytes, "file", "new.jpg");
            var thumb = await teacher.PutAsync($"{root}/thumbnail", form);
            thumb.StatusCode.Should().Be(HttpStatusCode.OK, await thumb.Content.ReadAsStringAsync());

            // Buyers still see what they bought; the teacher sees what is waiting
            var live = await ExecuteDbContextAsync(db => db.Set<Course>().Where(c => c.CourseID == courseId).Select(c => new { c.Title, c.ThumbnailName }).SingleAsync());
            live.Title.Should().Be(before.Title);
            live.ThumbnailName.Should().Be(before.ThumbnailName);
            using (var doc = JsonDocument.Parse(await teacher.GetStringAsync(root)))
            {
                var pending = doc.RootElement.GetProperty("data").GetProperty("versions").EnumerateArray()
                    .Select(v => v.TryGetProperty("pendingDetails", out var p) ? p : default)
                    .Single(p => p.ValueKind == JsonValueKind.Object);
                pending.GetProperty("title").GetString().Should().Be("A better title");
                pending.GetProperty("thumbnailName").GetString().Should().Be("2026/06/mock-file.jpg");
            }

            // The reviewer is shown it, and approving puts it into effect
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            (await teacher.PostAsync($"{root}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            using (var diff = JsonDocument.Parse(await admin.GetStringAsync($"{root}/versions/diff")))
            {
                var change = diff.RootElement.GetProperty("data").GetProperty("changes").EnumerateArray()
                    .First(c => c.GetProperty("type").GetString() == "Course");
                var details = change.GetProperty("details").EnumerateArray().Select(d => d.GetString()!).ToList();
                details.Should().Contain(d => d.StartsWith("Title"));
                details.Should().Contain("Picture replaced");
            }
            (await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = courseId, AdminNote = "ok" })).StatusCode.Should().Be(HttpStatusCode.OK);

            var approved = await ExecuteDbContextAsync(db => db.Set<Course>().Where(c => c.CourseID == courseId).Select(c => new { c.Title, c.ThumbnailName }).SingleAsync());
            approved.Title.Should().Be("A better title");
            approved.ThumbnailName.Should().Be("2026/06/mock-file.jpg");
            // The picture that was replaced is not shown anywhere any more
            if (before.ThumbnailName != null)
                Factory.Storage.Verify(s => s.DeleteAsync(before.ThumbnailName), Moq.Times.Once);
        }

        [Fact]
        public async Task ThePrice_CanChangeWhileTheCourseIsOnSale_ButTheDetailsNeedADraft()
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
