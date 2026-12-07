using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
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
    /// <summary>Content lives in versions: students are pinned to one, and a review is saved against the version it judged.</summary>
    public class CourseVersionFlowTests : IntegrationTestBase
    {
        public CourseVersionFlowTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<(Guid CourseId, Guid ChapterId)> CreateCourseAsync(bool published)
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var grade = await db.Set<Grade>().FirstAsync();
                var subject = await db.Set<Subject>().FirstAsync();
                var course = new Course(Guid.NewGuid(), "Versioned", "About", 10000m, "t.jpg", "versioned-" + Guid.NewGuid().ToString("N")[..6],
                    "none", "learn", teacher.UserID, grade.GradeID, subject.SubjectID, DateTime.UtcNow);
                var chapter = course.AddChapter("Chapter 1", "Basics", 1);
                if (published)
                    course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);
                await db.SaveChangesAsync();
                return (course.CourseID, chapter.ChapterID);
            });
        }

        [Fact]
        public async Task AnEnrollment_IsPinnedToTheVersionThatIsOnSale()
        {
            var (courseId, _) = await CreateCourseAsync(published: true);

            var enrollmentId = await ExecuteDbContextAsync(async db =>
            {
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var enrollment = new Enrollment(Guid.NewGuid(), student.UserID, courseId, null);
                db.Set<Enrollment>().Add(enrollment);
                await db.SaveChangesAsync();
                return enrollment.EnrollmentID;
            });

            var (pinned, live) = await ExecuteDbContextAsync(async db => (
                (await db.Set<Enrollment>().SingleAsync(e => e.EnrollmentID == enrollmentId)).CourseVersionID,
                (await db.Set<CourseVersion>().SingleAsync(v => v.CourseID == courseId && v.Status == CourseVersionStatus.Published)).CourseVersionID));
            pinned.Should().Be(live);
        }

        [Fact]
        public async Task TheChaptersOfACourse_BelongToItsVersion()
        {
            var (courseId, chapterId) = await CreateCourseAsync(published: true);

            var (chapterVersion, version) = await ExecuteDbContextAsync(async db => (
                (await db.Set<Chapter>().SingleAsync(c => c.ChapterID == chapterId)).CourseVersionID,
                (await db.Set<CourseVersion>().SingleAsync(v => v.CourseID == courseId)).CourseVersionID));
            chapterVersion.Should().Be(version);
        }

        [Fact]
        public async Task RejectingAReview_IsSavedOnTheVersion_AndMarksTheChapter()
        {
            var (courseId, chapterId) = await CreateCourseAsync(published: false);
            var policyId = await ExecuteDbContextAsync(async db =>
            {
                var policy = new Policy(Guid.NewGuid(), "Content Quality Policy");
                db.Set<Policy>().Add(policy);
                await db.SaveChangesAsync();
                return policy.PolicyID;
            });
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");

            var response = await admin.PostAsJsonAsync("/api/courses/review", new
            {
                CourseID = courseId,
                ViolatedPolicyIDs = new List<Guid> { policyId },
                ViolatedChapters = new[] { new { ViolatedChapterId = chapterId, AdminNote = "Too short" } },
                AdminNote = "Please fix"
            });

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var (course, version, chapter, policies) = await ExecuteDbContextAsync(async db => (
                await db.Set<Course>().SingleAsync(c => c.CourseID == courseId),
                await db.Set<CourseVersion>().SingleAsync(v => v.CourseID == courseId),
                await db.Set<Chapter>().SingleAsync(c => c.ChapterID == chapterId),
                await db.Set<ViolatedPolicy>().CountAsync(p => p.CourseID == courseId)));
            course.Status.Should().Be(CourseStatus.Rejected);
            version.Status.Should().Be(CourseVersionStatus.Rejected);
            version.RejectedAt.Should().NotBeNull();
            chapter.IsViolated.Should().BeTrue();
            chapter.AdminNote.Should().Be("Too short");
            policies.Should().Be(1);
        }

        [Fact]
        public async Task ApprovingAReview_PublishesTheVersion()
        {
            var (courseId, _) = await CreateCourseAsync(published: false);
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");

            var response = await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = courseId, AdminNote = "Good" });

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var (course, version) = await ExecuteDbContextAsync(async db => (
                await db.Set<Course>().SingleAsync(c => c.CourseID == courseId),
                await db.Set<CourseVersion>().SingleAsync(v => v.CourseID == courseId)));
            course.Status.Should().Be(CourseStatus.Published);
            version.Status.Should().Be(CourseVersionStatus.Published);
        }

        [Fact]
        public async Task TheTeacher_SeesTheChaptersOfTheVersionBeingWorkedOn()
        {
            var (courseId, chapterId) = await CreateCourseAsync(published: false);
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");

            var response = await teacher.GetAsync($"/api/courses/{courseId}");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await response.Content.ReadAsStringAsync();
            body.Should().Contain(chapterId.ToString());
            body.Should().Contain("viewingVersionID");
        }
    }
}
