using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using API.Models.Orders;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Aggregate;
using Domain.OrderManagement.Enum;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>Courses of one teacher bought together with one payment, and given back together.</summary>
    public class BundleTests : IntegrationTestBase
    {
        public BundleTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private Task<Guid> CourseAsync(decimal price) => ExecuteDbContextAsync(async db =>
        {
            var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
            var course = new Course(Guid.NewGuid(), "In a bundle", "About", price, "t.jpg", "bd-" + Guid.NewGuid().ToString("N")[..6], "none", "learn",
                teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
            course.AddChapter("Chapter", "Basics", 1).AddLesson("A", "o", "d", "https://example.com/a.mp4");
            course.MarkAsPublished(DateTime.UtcNow);
            db.Set<Course>().Add(course);
            await db.SaveChangesAsync();
            return course.CourseID;
        });

        private Task<List<Order>> OrdersAsync() =>
            ExecuteDbContextAsync(db => db.Set<Order>().AsNoTracking().Where(o => o.BundleID != null).OrderBy(o => o.PlatformAmount).ToListAsync());

        [Fact]
        public async Task OnePaymentBuysEveryCourse_AndARefundGivesThemAllBack()
        {
            var cheap = await CourseAsync(10000m);
            var dear = await CourseAsync(20000m);
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var other = await CreateAuthenticatedClientAsync("teacher2@example.com", "Password123!");
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var request = new { Title = "Both", Price = 20000m, CourseIDs = new[] { cheap, dear } };

            // Somebody else's courses, or no real saving, are refused
            (await other.PostAsJsonAsync("/api/teacher/bundles", request)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await teacher.PostAsJsonAsync("/api/teacher/bundles", new { request.Title, Price = 30000m, request.CourseIDs })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var created = await teacher.PostAsJsonAsync("/api/teacher/bundles", request);
            created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
            var bundleId = JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("data").GetGuid();
            (await Factory.CreateClient().GetStringAsync("/api/bundles")).Should().Contain("\"originalPrice\":30000");

            var bought = await student.PostAsync($"/api/bundles/{bundleId}/orders", null);
            bought.StatusCode.Should().Be(HttpStatusCode.OK, await bought.Content.ReadAsStringAsync());
            // Asking again hands back the same payment; buying one of its courses alone is refused
            (await student.PostAsync($"/api/bundles/{bundleId}/orders", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await student.PostAsJsonAsync("/api/orders", new CreateOrderRequestDto { CourseId = cheap })).StatusCode.Should().Be(HttpStatusCode.Conflict);

            var orders = await OrdersAsync();
            orders.Should().HaveCount(2);
            orders.Select(o => o.OrderCode).Distinct().Should().ContainSingle();
            orders.Sum(o => o.TotalAmount).Should().Be(20000m);
            orders.Select(o => o.TotalAmount).Should().BeEquivalentTo(new[] { 6666m, 13334m });

            await ReturnFromPayOsAsync(orders[0].OrderCode);
            await ReturnFromPayOsAsync(orders[0].OrderCode); // a retried delivery changes nothing
            (await OrdersAsync()).Should().OnlyContain(o => o.Status == OrderStatus.Paid);
            (await ExecuteDbContextAsync(db => db.Set<Enrollment>().CountAsync(e => e.CourseID == cheap || e.CourseID == dear))).Should().Be(2);

            // Asking for one course's money back asks for the whole bundle, and deciding one decides both
            var asked = await student.PostAsJsonAsync($"/api/orders/{orders[0].OrderID}/refund-request", new { Reason = "Not for me" });
            asked.StatusCode.Should().Be(HttpStatusCode.OK, await asked.Content.ReadAsStringAsync());
            var requests = await ExecuteDbContextAsync(db => db.Set<RefundRequest>().AsNoTracking().ToListAsync());
            requests.Should().HaveCount(2);

            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            var approved = await admin.PostAsJsonAsync($"/api/v2/admin/refunds/{requests[0].RefundRequestID}/approve", new { Note = "TRANSFER-1" });
            approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());

            (await OrdersAsync()).Should().OnlyContain(o => o.Status == OrderStatus.Refunded);
            (await ExecuteDbContextAsync(db => db.Set<Enrollment>().AnyAsync(e => e.CourseID == cheap || e.CourseID == dear))).Should().BeFalse();

            // A webhook replayed after the refund must not give the courses back
            await ReturnFromPayOsAsync(orders[0].OrderCode);
            (await OrdersAsync()).Should().OnlyContain(o => o.Status == OrderStatus.Refunded);
        }
    }
}
