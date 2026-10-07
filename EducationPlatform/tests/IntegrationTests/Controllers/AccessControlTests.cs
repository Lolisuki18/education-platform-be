using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Threading.Tasks;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Enum;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.Controllers
{
    /// <summary>Who may see and buy what: found while reviewing the API before the frontend starts.</summary>
    public class AccessControlTests : IntegrationTestBase
    {
        private const string Password = "Password123!";

        public AccessControlTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        /// <summary>Makes a course of teacher@example.com wait for review and returns its id.</summary>
        private async Task<Guid> UnpublishedCourseOfTeacherAsync()
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var course = await db.Set<Course>().FirstAsync(c => c.TeacherID == teacher.UserID);
                db.Entry(course).Property(c => c.Status).CurrentValue = CourseStatus.InReview;
                await db.SaveChangesAsync();
                return course.CourseID;
            });
        }

        // ------------------------------------------------------------------ buying

        [Fact]
        public async Task AStudent_CannotBuyACourseThatIsNotPublished()
        {
            var courseId = await UnpublishedCourseOfTeacherAsync();
            await LoginExistingUserAsync("student@example.com", Password);

            var response = await Client.PostAsJsonAsync("/api/orders", new { CourseId = courseId, SelectedCouponIds = new Guid[0] });

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Theory]
        [InlineData("teacher@example.com")]
        [InlineData("admin@example.com")]
        public async Task OnlyStudentsCanCreateOrders(string email)
        {
            var courseId = await ExecuteDbContextAsync(db => db.Set<Course>().Select(c => c.CourseID).FirstAsync());
            await LoginExistingUserAsync(email, Password);

            var response = await Client.PostAsJsonAsync("/api/orders", new { CourseId = courseId, SelectedCouponIds = new Guid[0] });

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        // ------------------------------------------------------------------ seeing unpublished courses

        [Fact]
        public async Task AnUnpublishedCourse_IsVisibleToItsOwnerAndToAdmins_ButNotToOtherTeachers()
        {
            var courseId = await UnpublishedCourseOfTeacherAsync();

            await LoginExistingUserAsync("teacher@example.com", Password);
            (await Client.GetAsync($"/api/courses/{courseId}")).StatusCode.Should().Be(HttpStatusCode.OK);

            await LoginExistingUserAsync("admin@example.com", Password);
            (await Client.GetAsync($"/api/courses/{courseId}")).StatusCode.Should().Be(HttpStatusCode.OK);

            await LoginExistingUserAsync("teacher2@example.com", Password);
            (await Client.GetAsync($"/api/courses/{courseId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

            await LoginExistingUserAsync("student@example.com", Password);
            (await Client.GetAsync($"/api/courses/{courseId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task AnUnpublishedCourse_IsNotVisibleToVisitors()
        {
            var courseId = await UnpublishedCourseOfTeacherAsync();

            (await Factory.CreateClient().GetAsync($"/api/courses/{courseId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        // ------------------------------------------------------------------ tokens

        [Fact]
        public async Task ATokenInACookie_IsNotAccepted()
        {
            await LoginExistingUserAsync("student@example.com", Password);
            var token = Client.DefaultRequestHeaders.Authorization!.Parameter!;

            var request = new HttpRequestMessage(HttpMethod.Get, "/api/user/me");
            request.Headers.Add("Cookie", $"access_token={token}");
            var response = await Factory.CreateClient().SendAsync(request);

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task ATokenInTheQueryString_IsNotAcceptedOutsideTheHubs()
        {
            await LoginExistingUserAsync("student@example.com", Password);
            var token = Client.DefaultRequestHeaders.Authorization!.Parameter!;

            var response = await Factory.CreateClient().GetAsync($"/api/user/me?access_token={token}");

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        // ------------------------------------------------------------------ uploads

        [Fact]
        public async Task ACourseThumbnail_MustBeARealImage()
        {
            await LoginExistingUserAsync("teacher@example.com", Password);
            var (gradeId, subjectId) = await ExecuteDbContextAsync(async db =>
                ((await db.Set<Domain.AcademicManagement.Aggregate.Grade>().FirstAsync()).GradeID,
                 (await db.Set<Domain.AcademicManagement.Aggregate.Subject>().FirstAsync()).SubjectID));

            async Task<HttpStatusCode> Create(byte[] bytes, string fileName)
            {
                var fields = new System.Collections.Generic.Dictionary<string, string>
                {
                    { "Title", "Thumb " + Guid.NewGuid().ToString("N")[..6] }, { "Description", "d" }, { "Price", "1000" },
                    { "ThumbnailName", "t" }, { "Prerequisites", "p" }, { "LearningOutcomes", "o" },
                    { "GradeID", gradeId.ToString() }, { "SubjectID", subjectId.ToString() }
                };
                var content = CreateMultipartFormContent(fields, bytes, "ThumbnailFile", fileName, "application/octet-stream");
                return (await Client.PostAsync("/api/courses", content)).StatusCode;
            }

            (await Create(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0 }, "thumb.jpg")).Should().Be(HttpStatusCode.OK);
            (await Create(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 }, "thumb.pdf")).Should().Be(HttpStatusCode.BadRequest);
            (await Create(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 }, "thumb.jpg")).Should().Be(HttpStatusCode.BadRequest);
            (await Create("<svg onload=alert(1)>"u8.ToArray(), "thumb.svg")).Should().Be(HttpStatusCode.BadRequest);
        }

        // ------------------------------------------------------------------ payment webhook

        [Fact]
        public async Task TheWebhook_RefusesAnAbsurdlyLargeBody()
        {
            var body = new StringContent(new string('x', 70 * 1024), Encoding.UTF8, "application/json");

            var response = await Factory.CreateClient().PostAsync("/api/orders/webhook", body);

            response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        }
    }
}
