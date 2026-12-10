using System;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>Students send answers to assignments; the teacher of the course marks them.</summary>
    public class AssignmentSubmissionTests : IntegrationTestBase
    {
        public AssignmentSubmissionTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private record Setup(Guid CourseId, Guid EnrollmentId, Guid AssignmentId);

        private async Task<Setup> CreateCourseWithAssignmentAsync()
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = new Course(Guid.NewGuid(), "Homework", "About", 10000m, "t.jpg", "homework-" + Guid.NewGuid().ToString("N")[..6], "none", "learn",
                    teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                var chapter = course.AddChapter("Chapter", "Basics", 1);
                var lesson = chapter.AddLesson("A", "o", "d", "https://example.com/a.mp4");
                var assignment = lesson.AddAssignment("Essay", "Write something", 10);
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);

                var enrollment = new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null);
                db.Set<Enrollment>().Add(enrollment);
                await db.SaveChangesAsync();
                return new Setup(course.CourseID, enrollment.EnrollmentID, assignment.AssignmentID);
            });
        }

        [Fact]
        public async Task TheStudentSends_TheTeacherMarks_TheStudentSeesTheMarkAndIsTold()
        {
            var s = await CreateCourseWithAssignmentAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var url = $"/api/enrollments/{s.EnrollmentId}/assignments/{s.AssignmentId}/submission";

            // Sending twice keeps one answer, the last one
            (await student.PutAsJsonAsync(url, new { Content = "first try" })).StatusCode.Should().Be(HttpStatusCode.OK);
            var second = await student.PutAsJsonAsync(url, new { Content = "second try" });
            second.StatusCode.Should().Be(HttpStatusCode.OK, await second.Content.ReadAsStringAsync());
            (await ExecuteDbContextAsync(db => db.Set<AssignmentSubmission>().CountAsync(x => x.EnrollmentID == s.EnrollmentId))).Should().Be(1);

            // The teacher sees it first in the list of what is waiting
            using var list = JsonDocument.Parse(await teacher.GetStringAsync($"/api/courses/{s.CourseId}/submissions?ungradedOnly=true"));
            var item = list.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().Single();
            item.GetProperty("content").GetString().Should().Be("second try");
            item.GetProperty("assignmentTitle").GetString().Should().Be("Essay");
            item.GetProperty("studentName").GetString().Should().Be("Student User");
            var submissionId = item.GetProperty("submissionID").GetGuid();

            // Out of range marks are refused; a good one is saved
            (await teacher.PostAsJsonAsync($"/api/submissions/{submissionId}/grade", new { Score = 11 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var graded = await teacher.PostAsJsonAsync($"/api/submissions/{submissionId}/grade", new { Score = 8, Feedback = "Good, add an example" });
            graded.StatusCode.Should().Be(HttpStatusCode.OK, await graded.Content.ReadAsStringAsync());

            // Nothing is waiting any more, and the student sees the mark and the feedback
            using var after = JsonDocument.Parse(await teacher.GetStringAsync($"/api/courses/{s.CourseId}/submissions?ungradedOnly=true"));
            after.RootElement.GetProperty("data").GetProperty("totalItems").GetInt32().Should().Be(0);
            using var mine = JsonDocument.Parse(await student.GetStringAsync(url));
            var data = mine.RootElement.GetProperty("data");
            data.GetProperty("score").GetInt32().Should().Be(8);
            data.GetProperty("maxScore").GetInt32().Should().Be(10);
            data.GetProperty("feedback").GetString().Should().Be("Good, add an example");

            (await ExecuteDbContextAsync(async db =>
            {
                var studentId = await db.Set<User>().Where(u => u.Email == "student@example.com").Select(u => u.UserID).SingleAsync();
                return await db.Set<Domain.NotificationManagement.Aggregate.Notification>()
                    .CountAsync(n => n.UserID == studentId && n.Title == "Your assignment was graded");
            })).Should().BeGreaterThanOrEqualTo(1);

            // A graded answer is final
            (await student.PutAsJsonAsync(url, new { Content = "too late" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task OnlyTheStudentOfTheEnrollmentSends_AndOnlyTheTeacherOfTheCourseMarks()
        {
            var s = await CreateCourseWithAssignmentAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var otherTeacher = await CreateAuthenticatedClientAsync("teacher2@example.com", "Password123!");
            var url = $"/api/enrollments/{s.EnrollmentId}/assignments/{s.AssignmentId}/submission";

            // An assignment that is not in the student's course is not found; an empty answer is refused
            (await student.PutAsJsonAsync($"/api/enrollments/{s.EnrollmentId}/assignments/{Guid.NewGuid()}/submission", new { Content = "x" }))
                .StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await student.PutAsJsonAsync(url, new { Content = "  " })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await teacher.PutAsJsonAsync(url, new { Content = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            (await student.PutAsJsonAsync(url, new { Content = "mine" })).StatusCode.Should().Be(HttpStatusCode.OK);
            var submissionId = await ExecuteDbContextAsync(db => db.Set<AssignmentSubmission>().Where(x => x.EnrollmentID == s.EnrollmentId).Select(x => x.SubmissionID).SingleAsync());

            // Another teacher cannot see or mark it; the student cannot mark it either
            (await otherTeacher.GetAsync($"/api/courses/{s.CourseId}/submissions")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await otherTeacher.PostAsJsonAsync($"/api/submissions/{submissionId}/grade", new { Score = 1 })).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await student.PostAsJsonAsync($"/api/submissions/{submissionId}/grade", new { Score = 10 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // Nobody else sees the answer of the student
            (await otherTeacher.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task TheAnswer_FollowsTheStudentToTheNewVersion_OfTheSameAssignment()
        {
            var s = await CreateCourseWithAssignmentAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            (await student.PutAsJsonAsync($"/api/enrollments/{s.EnrollmentId}/assignments/{s.AssignmentId}/submission", new { Content = "version one" })).StatusCode.Should().Be(HttpStatusCode.OK);

            // The teacher publishes a new version (a copy: the assignment gets a new id and remembers where it came from)
            (await teacher.PostAsync($"/api/courses/{s.CourseId}/draft", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.PostAsync($"/api/courses/{s.CourseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = s.CourseId, AdminNote = "ok" })).StatusCode.Should().Be(HttpStatusCode.OK);
            var copied = await ExecuteDbContextAsync(db => db.Set<Domain.CourseManagement.Entity.Assignment>()
                .Where(a => a.SourceAssignmentID == s.AssignmentId).Select(a => a.AssignmentID).SingleAsync());

            (await student.PostAsync($"/api/enrollments/{s.EnrollmentId}/upgrade", null)).StatusCode.Should().Be(HttpStatusCode.OK);

            // The answer is now on the assignment of the new version, and the student still sees it there
            (await ExecuteDbContextAsync(db => db.Set<AssignmentSubmission>().Where(x => x.EnrollmentID == s.EnrollmentId).Select(x => x.AssignmentID).SingleAsync()))
                .Should().Be(copied);
            using var mine = JsonDocument.Parse(await student.GetStringAsync($"/api/enrollments/{s.EnrollmentId}/assignments/{copied}/submission"));
            mine.RootElement.GetProperty("data").GetProperty("content").GetString().Should().Be("version one");
        }

        [Fact]
        public async Task TheAnswers_AreInThePersonalDataDownload_AndGoWhenTheAccountIsErased()
        {
            var s = await CreateCourseWithAssignmentAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            (await student.PutAsJsonAsync($"/api/enrollments/{s.EnrollmentId}/assignments/{s.AssignmentId}/submission", new { Content = "my private answer" })).StatusCode.Should().Be(HttpStatusCode.OK);

            using var export = JsonDocument.Parse(await student.GetStringAsync("/api/user/me/export"));
            var items = export.RootElement.GetProperty("data").GetProperty("assignmentSubmissions").EnumerateArray().ToList();
            items.Should().ContainSingle();
            items[0].GetProperty("content").GetString().Should().Be("my private answer");
            items[0].GetProperty("assignmentTitle").GetString().Should().Be("Essay");

            var erase = new HttpRequestMessage(HttpMethod.Delete, "/api/user/me") { Content = JsonContent.Create(new { Password = "Password123!" }) };
            var erased = await student.SendAsync(erase);
            erased.StatusCode.Should().Be(HttpStatusCode.OK, await erased.Content.ReadAsStringAsync());
            (await ExecuteDbContextAsync(db => db.Set<AssignmentSubmission>().CountAsync(x => x.EnrollmentID == s.EnrollmentId))).Should().Be(0);
        }
    }
}