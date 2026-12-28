using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Domain.EnrollmentManagement.Entity;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>A student who finishes a course gets a certificate that anybody can check by its code.</summary>
    public class CertificateTests : IntegrationTestBase
    {
        public CertificateTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<Guid> CreateEnrollmentAsync(bool finished, bool withAssignment = false)
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = new Course(Guid.NewGuid(), "Certified course", "About", 10000m, "t.jpg", "cert-" + Guid.NewGuid().ToString("N")[..6], "none", "learn",
                    teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                var chapter = course.AddChapter("Chapter", "Basics", 1);
                var lesson = chapter.AddLesson("A", "o", "d", "https://example.com/a.mp4");
                if (withAssignment)
                    lesson.AddAssignment("Essay", "Write", 10);
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);

                var enrollment = new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null);
                var chapterProgress = enrollment.CourseProgress.AddChapterProgress(chapter.ChapterID);
                var lessonProgress = chapterProgress.AddLessonProgress(lesson.LessonID);
                if (finished)
                    lessonProgress.MarkCompleted();

                var structure = new CourseStructure(new Dictionary<Guid, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>>
                {
                    [chapter.ChapterID] = new Dictionary<Guid, IReadOnlySet<Guid>> { [lesson.LessonID] = new HashSet<Guid>() }
                });
                enrollment.CourseProgress.RecalculateCompletion(structure);

                db.Set<Enrollment>().Add(enrollment);
                await db.SaveChangesAsync();
                return enrollment.EnrollmentID;
            });
        }

        [Fact]
        public async Task AStudentWhoFinished_GetsOneCertificate_ThatAnybodyCanCheck()
        {
            var enrollmentId = await CreateEnrollmentAsync(finished: true);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            var first = await student.PostAsync($"/api/enrollments/{enrollmentId}/certificate", null);
            first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
            using var firstDoc = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
            var code = firstDoc.RootElement.GetProperty("data").GetProperty("code").GetString()!;
            code.Should().MatchRegex("^EP-[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}$");
            firstDoc.RootElement.GetProperty("data").GetProperty("courseTitle").GetString().Should().Be("Certified course");

            // Asking again gives the same one, and it can be read back
            using var again = JsonDocument.Parse(await (await student.PostAsync($"/api/enrollments/{enrollmentId}/certificate", null)).Content.ReadAsStringAsync());
            again.RootElement.GetProperty("data").GetProperty("code").GetString().Should().Be(code);
            (await ExecuteDbContextAsync(db => db.Set<Certificate>().CountAsync(c => c.EnrollmentID == enrollmentId))).Should().Be(1);
            (await student.GetAsync($"/api/enrollments/{enrollmentId}/certificate")).StatusCode.Should().Be(HttpStatusCode.OK);

            // Anybody can check the code, without signing in (and in lower case)
            var anonymous = Factory.CreateClient();
            var check = await anonymous.GetAsync($"/api/certificates/{code.ToLowerInvariant()}");
            check.StatusCode.Should().Be(HttpStatusCode.OK, await check.Content.ReadAsStringAsync());
            using var checkDoc = JsonDocument.Parse(await check.Content.ReadAsStringAsync());
            var data = checkDoc.RootElement.GetProperty("data");
            data.GetProperty("valid").GetBoolean().Should().BeTrue();
            data.GetProperty("studentName").GetString().Should().Be("Student User");
            data.GetProperty("courseTitle").GetString().Should().Be("Certified course");
            data.GetProperty("teacherName").GetString().Should().Be("Teacher User");

            (await anonymous.GetAsync("/api/certificates/EP-AAAA-AAAA-AAAA")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task TheCertificatePage_ShowsTheNames_WithAQrCode_AndNeverRunsWhatSomebodyTypedInANameOrTitle()
        {
            var enrollmentId = await CreateEnrollmentAsync(finished: true);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            using var issued = JsonDocument.Parse(await (await student.PostAsync($"/api/enrollments/{enrollmentId}/certificate", null)).Content.ReadAsStringAsync());
            var code = issued.RootElement.GetProperty("data").GetProperty("code").GetString()!;
            await ExecuteDbContextAsync(async db =>
            {
                await db.Database.ExecuteSqlRawAsync("UPDATE \"Courses\" SET \"Title\" = '<script>alert(1)</script> Trần Văn' WHERE \"CourseID\" = (SELECT \"CourseID\" FROM \"Enrollments\" WHERE \"EnrollmentID\" = {0})", enrollmentId);
                return 0;
            });

            var page = await Factory.CreateClient().GetAsync($"/api/certificates/{code}/document");
            page.StatusCode.Should().Be(HttpStatusCode.OK);
            page.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
            page.Headers.GetValues("Content-Security-Policy").Single().Should().Contain("default-src 'none'");

            var html = await page.Content.ReadAsStringAsync();
            html.Should().Contain("Student User").And.Contain(code).And.Contain("<svg").And.Contain("&lt;script&gt;alert(1)&lt;/script&gt; Trần Văn");
            html.Should().NotContain("<script>alert");

            // With a public address configured, that address (not the Host header of the request) goes into the QR code
            using var configured = Factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { { "App:PublicApiUrl", "https://api.example.org/" } })));
            var withBase = await configured.CreateClient().GetStringAsync($"/api/certificates/{code}/document");
            withBase.Should().Contain($"https://api.example.org/api/certificates/{code}").And.NotContain("localhost/api/certificates");

            (await Factory.CreateClient().GetAsync("/api/certificates/EP-AAAA-AAAA-AAAA/document")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task ThereIsNoCertificate_UntilTheCourseIsFinished_AndOnlyForItsOwner()
        {
            var enrollmentId = await CreateEnrollmentAsync(finished: false);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            (await student.PostAsync($"/api/enrollments/{enrollmentId}/certificate", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await student.GetAsync($"/api/enrollments/{enrollmentId}/certificate")).StatusCode.Should().Be(HttpStatusCode.NotFound);

            // Somebody else's enrollment is not theirs to certify
            var finishedId = await CreateEnrollmentAsync(finished: true);
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            (await teacher.PostAsync($"/api/enrollments/{finishedId}/certificate", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task TheCertificate_WaitsForEveryAssignmentToBeAnswered()
        {
            var enrollmentId = await CreateEnrollmentAsync(finished: true, withAssignment: true);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            var refused = await student.PostAsync($"/api/enrollments/{enrollmentId}/certificate", null);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should().Contain("assignment");

            var assignmentId = await ExecuteDbContextAsync(async db =>
            {
                var courseId = await db.Set<Enrollment>().Where(e => e.EnrollmentID == enrollmentId).Select(e => e.CourseID).SingleAsync();
                return await db.Set<Domain.CourseManagement.Entity.Assignment>()
                    .Where(a => db.Set<Domain.CourseManagement.Entity.Lesson>().Any(l => l.LessonID == a.LessonID
                        && db.Set<Domain.CourseManagement.Entity.Chapter>().Any(c => c.ChapterID == l.ChapterID
                            && db.Set<Domain.CourseManagement.Entity.CourseVersion>().Any(v => v.CourseVersionID == c.CourseVersionID && v.CourseID == courseId))))
                    .Select(a => a.AssignmentID).SingleAsync();
            });
            (await student.PutAsJsonAsync($"/api/enrollments/{enrollmentId}/assignments/{assignmentId}/submission", new { Content = "done" })).StatusCode.Should().Be(HttpStatusCode.OK);

            (await student.PostAsync($"/api/enrollments/{enrollmentId}/certificate", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }
}