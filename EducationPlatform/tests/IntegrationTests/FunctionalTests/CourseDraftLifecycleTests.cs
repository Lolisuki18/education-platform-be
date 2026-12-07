using System;
using System.Linq;
using System.Net;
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
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>A published course gets a new version through a draft, while the students already in it keep the version they have.</summary>
    public class CourseDraftLifecycleTests : IntegrationTestBase
    {
        public CourseDraftLifecycleTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<(Guid CourseId, Guid ChapterId, Guid EnrollmentId)> CreatePublishedCourseWithAStudentAsync()
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var grade = await db.Set<Grade>().FirstAsync();
                var subject = await db.Set<Subject>().FirstAsync();
                var course = new Course(Guid.NewGuid(), "Lifecycle", "About", 10000m, "t.jpg", "lifecycle-" + Guid.NewGuid().ToString("N")[..6],
                    "none", "learn", teacher.UserID, grade.GradeID, subject.SubjectID, DateTime.UtcNow);
                var chapter = course.AddChapter("Original chapter", "Basics", 1);
                chapter.AddLesson("Lesson", "Know it", "Intro", "https://example.com/v");
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);

                var enrollment = new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null);
                db.Set<Enrollment>().Add(enrollment);
                await db.SaveChangesAsync();
                return (course.CourseID, chapter.ChapterID, enrollment.EnrollmentID);
            });
        }

        [Fact]
        public async Task ANewVersion_GoesLive_WhileTheStudentKeepsLearningFromTheOldOne()
        {
            var (courseId, originalChapterId, enrollmentId) = await CreatePublishedCourseWithAStudentAsync();
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            // The teacher starts a draft: a copy, with its own chapters
            var started = await teacher.PostAsync($"/api/courses/{courseId}/draft", null);
            started.StatusCode.Should().Be(HttpStatusCode.OK, await started.Content.ReadAsStringAsync());
            var draftId = (await started.Content.ReadFromJsonAsync<ApiResponse<Guid>>())!.Data;

            var chaptersByVersion = await ExecuteDbContextAsync(db => db.Set<Chapter>()
                .Where(c => c.CourseID == courseId)
                .Select(c => new { c.ChapterID, c.CourseVersionID, c.SourceChapterID })
                .ToListAsync());
            chaptersByVersion.Should().HaveCount(2);
            var draftChapter = chaptersByVersion.Single(c => c.CourseVersionID == draftId);
            draftChapter.SourceChapterID.Should().Be(originalChapterId);

            // The course is still on sale, and the lesson was copied too
            (await ExecuteDbContextAsync(db => db.Set<Course>().Where(c => c.CourseID == courseId).Select(c => c.Status).SingleAsync()))
                .Should().Be(CourseStatus.Published);
            (await ExecuteDbContextAsync(db => db.Set<Lesson>().CountAsync(l => l.ChapterID == draftChapter.ChapterID))).Should().Be(1);

            // The teacher sees the draft's chapters
            using (var detail = JsonDocument.Parse(await teacher.GetStringAsync($"/api/courses/{courseId}")))
            {
                detail.RootElement.GetProperty("data").GetProperty("viewingVersionID").GetGuid().Should().Be(draftId);
            }

            // A second draft cannot be started
            (await teacher.PostAsync($"/api/courses/{courseId}/draft", null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // The student is not affected while it is a draft
            (await student.GetStringAsync($"/api/enrollments/{enrollmentId}")).Should().Contain(originalChapterId.ToString());

            // Submitted, approved
            (await teacher.PostAsync($"/api/courses/{courseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = courseId, AdminNote = "Better" })).StatusCode.Should().Be(HttpStatusCode.OK);

            var versions = await ExecuteDbContextAsync(db => db.Set<CourseVersion>().Where(v => v.CourseID == courseId).OrderBy(v => v.Number).ToListAsync());
            versions.Select(v => v.Status).Should().Equal(CourseVersionStatus.Superseded, CourseVersionStatus.Published);

            // The student is still pinned to the old version and sees its chapters only
            var pinned = await ExecuteDbContextAsync(db => db.Set<Enrollment>().Where(e => e.EnrollmentID == enrollmentId).Select(e => e.CourseVersionID).SingleAsync());
            pinned.Should().Be(versions[0].CourseVersionID);
            var enrollmentJson = await student.GetStringAsync($"/api/enrollments/{enrollmentId}");
            enrollmentJson.Should().Contain(originalChapterId.ToString());
            enrollmentJson.Should().NotContain(draftChapter.ChapterID.ToString());

            // Somebody who buys now gets the new version
            var newcomerEnrollment = await ExecuteDbContextAsync(async db =>
            {
                var other = await db.Set<User>().FirstAsync(u => u.Email == "admin@example.com");
                var enrollment = new Enrollment(Guid.NewGuid(), other.UserID, courseId, null);
                db.Set<Enrollment>().Add(enrollment);
                await db.SaveChangesAsync();
                return enrollment.EnrollmentID;
            });
            (await ExecuteDbContextAsync(db => db.Set<Enrollment>().Where(e => e.EnrollmentID == newcomerEnrollment).Select(e => e.CourseVersionID).SingleAsync()))
                .Should().Be(versions[1].CourseVersionID);
        }

        [Fact]
        public async Task ARejectedDraft_LeavesTheCourseOnSale()
        {
            var (courseId, _, _) = await CreatePublishedCourseWithAStudentAsync();
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            var policyId = await ExecuteDbContextAsync(async db =>
            {
                var policy = new Policy(Guid.NewGuid(), "Content Quality Policy");
                db.Set<Policy>().Add(policy);
                await db.SaveChangesAsync();
                return policy.PolicyID;
            });
            (await teacher.PostAsync($"/api/courses/{courseId}/draft", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.PostAsync($"/api/courses/{courseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);

            var review = await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = courseId, ViolatedPolicyIDs = new[] { policyId }, AdminNote = "No" });

            review.StatusCode.Should().Be(HttpStatusCode.OK, await review.Content.ReadAsStringAsync());
            var versions = await ExecuteDbContextAsync(db => db.Set<CourseVersion>().Where(v => v.CourseID == courseId).OrderBy(v => v.Number).ToListAsync());
            versions.Select(v => v.Status).Should().Equal(CourseVersionStatus.Published, CourseVersionStatus.Rejected);
            (await ExecuteDbContextAsync(db => db.Set<Course>().Where(c => c.CourseID == courseId).Select(c => c.Status).SingleAsync()))
                .Should().Be(CourseStatus.Published);
        }

        [Fact]
        public async Task AStudent_CannotStartADraft()
        {
            var (courseId, _, _) = await CreatePublishedCourseWithAStudentAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            (await student.PostAsync($"/api/courses/{courseId}/draft", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }
}
