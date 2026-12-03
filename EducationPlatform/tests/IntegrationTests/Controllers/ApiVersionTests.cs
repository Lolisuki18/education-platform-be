using System;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Domain.CourseManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Aggregate;
using Domain.OrderManagement.ValueObject;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.Controllers
{
    /// <summary>What v1 and v2 each promise: same endpoints, but the paid state and the error body differ.</summary>
    public class ApiVersionTests : IntegrationTestBase
    {
        private const string Password = "Password123!";

        public ApiVersionTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task SeedOrdersAsync()
        {
            await ExecuteDbContextAsync(async db =>
            {
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var courses = await db.Set<Course>().Take(2).ToListAsync();

                var paid = new Order(Guid.NewGuid(), Commission.Create(0.2m, 100m), student.UserID, courses[0].CourseID, null);
                paid.StudentPaid(DateTime.UtcNow);
                paid.ClearDomainEvents(); // no enrollment or e-mail for this fixture

                var cancelled = new Order(Guid.NewGuid(), Commission.Create(0.2m, 100m), student.UserID, courses[1].CourseID, null);
                cancelled.Cancel();

                db.Set<Order>().AddRange(paid, cancelled);
                await db.SaveChangesAsync();
            });
        }

        private async Task<JsonElement> GetJsonAsync(string url)
        {
            var response = await Client.GetAsync(url);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
        }

        private static string[] Statuses(JsonElement body) =>
            body.GetProperty("data").GetProperty("items").EnumerateArray()
                .Select(o => o.GetProperty("status").GetString()!).OrderBy(s => s).ToArray();

        [Theory]
        [InlineData("/api/orders")]
        [InlineData("/api/v1/orders")]
        public async Task V1_KeepsCallingThePaidStateByItsHistoricalName(string url)
        {
            await LoginExistingUserAsync("student@example.com", Password);
            await SeedOrdersAsync();

            Statuses(await GetJsonAsync(url)).Should().Equal("Cancelled", "Pending");
        }

        [Fact]
        public async Task V2_CallsItPaid()
        {
            await LoginExistingUserAsync("student@example.com", Password);
            await SeedOrdersAsync();

            Statuses(await GetJsonAsync("/api/v2/orders")).Should().Equal("Cancelled", "Paid");
        }

        [Theory]
        [InlineData("/api/v1/orders?status=Pending")]
        [InlineData("/api/v1/orders?status=Paid")]
        [InlineData("/api/v2/orders?status=Pending")]
        [InlineData("/api/v2/orders?status=Paid")]
        public async Task TheStatusFilter_AcceptsBothNames_OnBothVersions(string url)
        {
            await LoginExistingUserAsync("student@example.com", Password);
            await SeedOrdersAsync();

            var body = await GetJsonAsync(url);

            body.GetProperty("data").GetProperty("totalItems").GetInt32().Should().Be(1);
        }

        [Fact]
        public async Task AControllerError_IsTheEnvelopeInV1_AndProblemDetailsInV2()
        {
            var v1 = await Client.GetAsync("/api/v1/academic/grades?includeInactive=true");
            var v2 = await Client.GetAsync("/api/v2/academic/grades?includeInactive=true");

            v1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            v2.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            var v1Body = JsonDocument.Parse(await v1.Content.ReadAsStringAsync()).RootElement;
            v1Body.GetProperty("isSuccess").GetBoolean().Should().BeFalse();
            v1Body.GetProperty("statusCode").GetInt32().Should().Be(403);

            v2.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
            var v2Body = JsonDocument.Parse(await v2.Content.ReadAsStringAsync()).RootElement;
            v2Body.GetProperty("status").GetInt32().Should().Be(403);
            v2Body.GetProperty("title").GetString().Should().Be("Forbidden");
            v2Body.GetProperty("detail").GetString().Should().Contain("Only Admin");
            v2Body.TryGetProperty("isSuccess", out _).Should().BeFalse();
        }

        [Fact]
        public async Task EveryV1Endpoint_IsAlsoReachableUnderV2()
        {
            var v1 = await Client.GetAsync("/api/v1/academic/grades");
            var v2 = await Client.GetAsync("/api/v2/academic/grades");

            v1.StatusCode.Should().Be(HttpStatusCode.OK);
            v2.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task AnUnknownVersion_IsRefused_NotRoutedToTheDefault()
        {
            var response = await Client.GetAsync("/api/v9/academic/grades");

            response.IsSuccessStatusCode.Should().BeFalse("only the versions the API declares exist");
        }
    }
}
