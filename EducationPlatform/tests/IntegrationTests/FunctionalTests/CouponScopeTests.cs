using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using API.Models.Orders;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Aggregate;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>A percentage coupon, and a coupon that only works for one course.</summary>
    public class CouponScopeTests : IntegrationTestBase
    {
        public CouponScopeTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<Guid> PublishedCourseAsync(string title)
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var course = new Course(Guid.NewGuid(), title, "About", 10000m, "t.jpg", "cp-" + Guid.NewGuid().ToString("N")[..6], "none", "learn",
                    teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                course.AddChapter("Chapter", "Basics", 1).AddLesson("A", "o", "d", "https://example.com/a.mp4");
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);
                await db.SaveChangesAsync();
                return course.CourseID;
            });
        }

        private async Task<decimal> PaidAmountAsync(Guid courseId) =>
            await ExecuteDbContextAsync(db => db.Set<Order>().Where(o => o.CourseID == courseId).Select(o => o.PlatformAmount + o.TeacherAmount).SingleAsync());

        [Fact]
        public async Task ACouponForOneCourse_TakesAPercentageOffThatCourse_AndIsIgnoredOnTheOthers()
        {
            var target = await PublishedCourseAsync("Target");
            var other = await PublishedCourseAsync("Other");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            // Percentage out of range / both missing are refused
            var request = new { Code = "QUARTER", Description = "25% off", DiscountAmount = 0m, StartDate = DateTime.UtcNow.AddMinutes(-1), ExpiredDate = DateTime.UtcNow.AddDays(3), MaxUsage = 5, DiscountPercent = 150, CourseID = target };
            (await admin.PostAsJsonAsync("/api/admin/coupons", request)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await admin.PostAsJsonAsync("/api/admin/coupons", new { request.Code, request.Description, DiscountAmount = 0m, request.StartDate, request.ExpiredDate, request.MaxUsage })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var created = await admin.PostAsJsonAsync("/api/admin/coupons", new { request.Code, request.Description, request.DiscountAmount, request.StartDate, request.ExpiredDate, request.MaxUsage, DiscountPercent = 25, CourseID = target });
            created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
            var couponId = await ExecuteDbContextAsync(db => db.Set<Coupon>().Where(c => c.Code == "QUARTER").Select(c => c.CouponID).SingleAsync());

            // Not for this course: it is skipped and the full price is charged (and the coupon is not used up)
            (await student.PostAsJsonAsync("/api/orders", new CreateOrderRequestDto { CourseId = other, SelectedCouponIds = new List<Guid> { couponId } })).StatusCode.Should().Be(HttpStatusCode.OK);
            (await PaidAmountAsync(other)).Should().Be(10000m);
            (await ExecuteDbContextAsync(db => db.Set<Coupon>().Where(c => c.CouponID == couponId).Select(c => c.CurrentUsage).SingleAsync())).Should().Be(0);

            (await student.PostAsJsonAsync("/api/orders", new CreateOrderRequestDto { CourseId = target, SelectedCouponIds = new List<Guid> { couponId } })).StatusCode.Should().Be(HttpStatusCode.OK);
            (await PaidAmountAsync(target)).Should().Be(7500m);
            (await ExecuteDbContextAsync(db => db.Set<Coupon>().Where(c => c.CouponID == couponId).Select(c => c.CurrentUsage).SingleAsync())).Should().Be(1);
        }
    }
}
