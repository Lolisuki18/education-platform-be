using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using API.Models.Auth;
using API.Models.Common;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>The limits are off in every other test; here they are switched on to prove they bite.</summary>
    public class RateLimitPolicyTests : IntegrationTestBase
    {
        public RateLimitPolicyTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private WebApplicationFactory<Program> Limited() =>
            Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { { "RateLimiting:Enabled", "true" } })));

        private static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> factory, string email)
        {
            var client = factory.CreateClient();
            var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto { Email = email, Password = "Password123!" });
            login.EnsureSuccessStatusCode();
            var token = (await login.Content.ReadFromJsonAsync<ApiResponse<LoginResponseDto>>())!.Data!.AccessToken;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        [Fact]
        public async Task TheCertificateLookup_AllowsThirtyAMinute_ThenSaysTooManyRequests()
        {
            using var factory = Limited();
            var client = factory.CreateClient();

            var statuses = new List<HttpStatusCode>();
            for (var i = 0; i < 31; i++)
                statuses.Add((await client.GetAsync("/api/certificates/EP-AAAA-BBBB-CCCC")).StatusCode);

            statuses.Take(30).Should().OnlyContain(s => s == HttpStatusCode.NotFound);
            statuses[30].Should().Be(HttpStatusCode.TooManyRequests);
        }

        [Fact]
        public async Task QuestionsAndReplies_AreLimitedToTenAMinutePerPerson()
        {
            var (courseId, lessonId) = await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = new Course(Guid.NewGuid(), "Limited", "About", 10000m, "t.jpg", "lim-" + Guid.NewGuid().ToString("N")[..6], "none", "learn",
                    teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                var lesson = course.AddChapter("Chapter", "Basics", 1).AddLesson("A", "o", "d", "https://example.com/a.mp4");
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);
                db.Set<Enrollment>().Add(new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null));
                await db.SaveChangesAsync();
                return (course.CourseID, lesson.LessonID);
            });

            using var factory = Limited();
            var student = await SignInAsync(factory, "student@example.com");
            var url = $"/api/courses/{courseId}/lessons/{lessonId}/questions";

            var statuses = new List<HttpStatusCode>();
            for (var i = 0; i < 11; i++)
                statuses.Add((await student.PostAsJsonAsync(url, new { Body = $"Question {i}" })).StatusCode);

            statuses.Take(10).Should().OnlyContain(s => s == HttpStatusCode.OK);
            statuses[10].Should().Be(HttpStatusCode.TooManyRequests);

            // Reading is not limited by this policy
            (await student.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }
}
