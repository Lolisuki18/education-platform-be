using System;
using System.Linq;
using System.Net;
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
    public class WishlistAndRecommendationTests : IntegrationTestBase
    {
        public WishlistAndRecommendationTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<Guid> CreatePublishedCourseAsync(string title, Guid subjectId, Guid gradeId, bool enrollStudent = false, int otherEnrollments = 0)
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = new Course(Guid.NewGuid(), title, "About", 10000m, "t.jpg", "c-" + Guid.NewGuid().ToString("N")[..8], "none", "learn",
                    teacher.UserID, gradeId, subjectId, DateTime.UtcNow);
                course.AddChapter("Chapter", "Basics", 1).AddLesson("A", "o", "d", "https://example.com/a.mp4");
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);
                if (enrollStudent)
                    db.Set<Enrollment>().Add(new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null));
                await db.SaveChangesAsync();
                return course.CourseID;
            });
        }

        [Fact]
        public async Task AStudent_SavesAndForgetsCourses_WithoutDuplicates()
        {
            var grade = await ExecuteDbContextAsync(db => db.Set<Grade>().Select(g => g.GradeID).FirstAsync());
            var subject = await ExecuteDbContextAsync(db => db.Set<Subject>().Select(s => s.SubjectID).FirstAsync());
            var courseId = await CreatePublishedCourseAsync("Saved for later", subject, grade);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            (await student.PutAsync($"/api/wishlist/{courseId}", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await student.PutAsync($"/api/wishlist/{courseId}", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await ExecuteDbContextAsync(db => db.Set<WishlistItem>().CountAsync(w => w.CourseID == courseId))).Should().Be(1);

            using (var list = JsonDocument.Parse(await student.GetStringAsync("/api/wishlist")))
            {
                var data = list.RootElement.GetProperty("data");
                data.GetProperty("totalItems").GetInt32().Should().Be(1);
                data.GetProperty("items").EnumerateArray().Single().GetProperty("title").GetString().Should().Be("Saved for later");
            }

            (await student.DeleteAsync($"/api/wishlist/{courseId}")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await student.DeleteAsync($"/api/wishlist/{courseId}")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await ExecuteDbContextAsync(db => db.Set<WishlistItem>().CountAsync(w => w.CourseID == courseId))).Should().Be(0);

            // A course that does not exist cannot be saved
            (await student.PutAsync($"/api/wishlist/{Guid.NewGuid()}", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task TheSuggestions_FollowTheStudentsSubject_LeaveOutWhatTheyOwn_AndPutPopularFirst()
        {
            var (grade, math, other) = await ExecuteDbContextAsync(async db =>
            {
                var g = await db.Set<Grade>().Select(x => x.GradeID).FirstAsync();
                var m = await db.Set<Subject>().Select(x => x.SubjectID).FirstAsync();
                var o = new Subject(Guid.NewGuid(), "PHYS", "Physics", g);
                db.Set<Subject>().Add(o);
                await db.SaveChangesAsync();
                return (g, m, o.SubjectID);
            });
            // The student owns a math course; there are two more math courses and a physics one
            var owned = await CreatePublishedCourseAsync("Owned math", math, grade, enrollStudent: true);
            var mathA = await CreatePublishedCourseAsync("Math A", math, grade);
            var mathB = await CreatePublishedCourseAsync("Math B", math, grade);
            var physics = await CreatePublishedCourseAsync("Physics", other, grade);

            // Math B has a following
            await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher2@example.com");
                db.Set<Enrollment>().Add(new Enrollment(Guid.NewGuid(), teacher.UserID, mathB, null));
                await db.SaveChangesAsync();
                return 0;
            });

            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            using var doc = JsonDocument.Parse(await student.GetStringAsync("/api/courses/recommended?limit=10"));
            var ids = doc.RootElement.GetProperty("data").EnumerateArray().Select(c => c.GetProperty("courseID").GetGuid()).ToList();

            ids.Should().NotContain(owned);
            // Same subject and grade first (the popular one before the other); the others follow
            ids.Take(2).Should().Equal(mathB, mathA);
            ids.Should().Contain(physics);
        }
    }
}
