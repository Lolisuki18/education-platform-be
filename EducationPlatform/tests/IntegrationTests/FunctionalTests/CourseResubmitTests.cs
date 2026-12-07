using System;
using System.Net;
using System.Threading.Tasks;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Enum;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>A rejected course goes back to the administrators when its own teacher asks for it.</summary>
    public class CourseResubmitTests : IntegrationTestBase
    {
        public CourseResubmitTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<Guid> CreateRejectedCourseAsync()
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var grade = await db.Set<Grade>().FirstAsync();
                var subject = await db.Set<Subject>().FirstAsync();
                var course = new Course(Guid.NewGuid(), "Rejected", "Needs work", 10000m, "t.jpg", "rejected-" + Guid.NewGuid().ToString("N")[..6],
                    "none", "learn", teacher.UserID, grade.GradeID, subject.SubjectID, DateTime.UtcNow);
                course.MarkAsRejected(DateTime.UtcNow, "Please fix");
                db.Set<Course>().Add(course);
                await db.SaveChangesAsync();
                return course.CourseID;
            });
        }

        [Fact]
        public async Task TheTeacher_CanSubmitARejectedCourseAgain()
        {
            var courseId = await CreateRejectedCourseAsync();
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");

            var response = await teacher.PostAsync($"/api/courses/{courseId}/resubmit", null);

            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var status = await ExecuteDbContextAsync(db => db.Set<Course>().Where(c => c.CourseID == courseId).Select(c => c.Status).SingleAsync());
            status.Should().Be(CourseStatus.InReview);
        }

        [Fact]
        public async Task ACourseThatIsNotRejected_CannotBeSubmittedAgain()
        {
            var courseId = await CreateRejectedCourseAsync();
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            (await teacher.PostAsync($"/api/courses/{courseId}/resubmit", null)).StatusCode.Should().Be(HttpStatusCode.OK);

            var again = await teacher.PostAsync($"/api/courses/{courseId}/resubmit", null);

            again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task AStudent_CannotSubmitACourse()
        {
            var courseId = await CreateRejectedCourseAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            var response = await student.PostAsync($"/api/courses/{courseId}/resubmit", null);

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }
}
