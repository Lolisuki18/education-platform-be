using System;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using API.Models.Common;
using Application.Results;
using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Aggregate;
using Domain.OrderManagement.Enum;
using Domain.OrderManagement.ValueObject;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.Controllers
{
    /// <summary>The refund worklist: a payment for a course the student already has is recorded, and administrators resolve it once.</summary>
    public class AdminPaymentsTests : IntegrationTestBase
    {
        private const string Password = "Password123!";
        private const string Url = "/api/v2/admin/payments/duplicates";

        public AdminPaymentsTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<Guid> SeedDuplicateAsync(decimal amount = 250_000m)
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = await db.Set<Course>().FirstAsync();
                var order = new Order(Guid.NewGuid(), Commission.Create(0.15m, amount), student.UserID, course.CourseID, null);
                order.StudentPaid(DateTime.UtcNow);
                order.ClearDomainEvents();
                db.Set<Order>().Add(order);

                var duplicate = new DuplicatePayment(order.OrderID, student.UserID, course.CourseID, amount, DateTime.UtcNow);
                db.Set<DuplicatePayment>().Add(duplicate);
                await db.SaveChangesAsync();
                return duplicate.DuplicatePaymentID;
            });
        }

        private async Task<PagedResult<DuplicatePaymentDTO>> ListAsync(string query = "")
        {
            var response = await Client.GetAsync(Url + query);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ApiResponse<PagedResult<DuplicatePaymentDTO>>>())!.Data!;
        }

        [Fact]
        public async Task OnlyAnAdministrator_CanSeeTheWorklist()
        {
            (await Client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            await LoginExistingUserAsync("student@example.com", Password);
            (await Client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            await LoginExistingUserAsync("admin@example.com", Password);
            (await Client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task APaymentForACourseTheStudentAlreadyHas_LandsOnTheWorklist()
        {
            // The student is enrolled, then pays an order that was still awaiting payment: the real flow, through PayOS's return
            await LoginExistingUserAsync("student@example.com", Password);
            var (orderCode, orderId) = await ExecuteDbContextAsync(async db =>
            {
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = await db.Set<Course>().FirstAsync();
                db.Set<Enrollment>().Add(new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null));

                var order = new Order(Guid.NewGuid(), Commission.Create(0.15m, 300_000m), student.UserID, course.CourseID, DateTime.UtcNow.AddMinutes(10));
                order.AttachCheckoutUrl("https://pay.example/checkout");
                db.Set<Order>().Add(order);
                await db.SaveChangesAsync();
                return (order.OrderCode, order.OrderID);
            });

            (await ReturnFromPayOsAsync(orderCode)).StatusCode.Should().Be(HttpStatusCode.Redirect);

            await LoginExistingUserAsync("admin@example.com", Password);
            var open = await ListAsync("?status=Open");
            open.TotalItems.Should().Be(1);
            var item = open.Items.Single();
            item.OrderID.Should().Be(orderId);
            item.OrderCode.Should().Be(orderCode);
            item.Amount.Should().Be(300_000m);
            item.StudentEmail.Should().Be("student@example.com");
            item.CourseTitle.Should().NotBeNullOrEmpty();
            item.Status.Should().Be(DuplicatePaymentStatus.Open);

            // Paying again (PayOS may call twice) must not create a second record
            await ReturnFromPayOsAsync(orderCode);
            (await ListAsync()).TotalItems.Should().Be(1);
        }

        [Fact]
        public async Task ARefund_IsRecordedOnce_WithWhoAndWhy()
        {
            var id = await SeedDuplicateAsync();
            await LoginExistingUserAsync("admin@example.com", Password);

            var refund = await Client.PostAsJsonAsync($"{Url}/{id}/refund", new { note = "FT26123456789" });
            refund.StatusCode.Should().Be(HttpStatusCode.OK, await refund.Content.ReadAsStringAsync());

            var resolved = (await ListAsync("?status=Refunded")).Items.Single();
            resolved.ResolutionNote.Should().Be("FT26123456789");
            resolved.ResolvedAt.Should().NotBeNull();
            resolved.ResolvedByUserID.Should().NotBeNull();
            (await ListAsync("?status=Open")).TotalItems.Should().Be(0);

            // Refunding the same payment again would pay the student twice
            var again = await Client.PostAsJsonAsync($"{Url}/{id}/refund", new { note = "FT26999999999" });
            again.StatusCode.Should().Be(HttpStatusCode.Conflict);
            var dismissAfter = await Client.PostAsJsonAsync($"{Url}/{id}/dismiss", new { note = "oops" });
            dismissAfter.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        [Fact]
        public async Task Dismissing_NeedsAReason_AndAnUnknownIdIsNotFound()
        {
            var id = await SeedDuplicateAsync();
            await LoginExistingUserAsync("admin@example.com", Password);

            (await Client.PostAsJsonAsync($"{Url}/{id}/dismiss", new { note = "" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await Client.PostAsJsonAsync($"{Url}/{Guid.NewGuid()}/dismiss", new { note = "reason" })).StatusCode.Should().Be(HttpStatusCode.NotFound);

            (await Client.PostAsJsonAsync($"{Url}/{id}/dismiss", new { note = "student keeps it as credit" })).StatusCode.Should().Be(HttpStatusCode.OK);
            (await ListAsync("?status=Dismissed")).TotalItems.Should().Be(1);
        }

        [Fact]
        public async Task AStudent_CannotResolveAnything()
        {
            var id = await SeedDuplicateAsync();
            await LoginExistingUserAsync("student@example.com", Password);

            (await Client.PostAsJsonAsync($"{Url}/{id}/refund", new { note = "mine" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            await ExecuteDbContextAsync(async db =>
                (await db.Set<DuplicatePayment>().AsNoTracking().SingleAsync()).Status.Should().Be(DuplicatePaymentStatus.Open));
        }
    }
}
