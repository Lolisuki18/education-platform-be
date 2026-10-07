using System;
using System.Collections.Generic;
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
using Domain.OrderManagement.ValueObject;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.Controllers
{
    /// <summary>Every list answers with the same page shape (items, pageIndex, pageSize, totalItems), so one frontend component fits all.</summary>
    public class PagingContractTests : IntegrationTestBase
    {
        private const string Password = "Password123!";

        public PagingContractTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<PagedResult<T>> GetPage<T>(string url)
        {
            var response = await Client.GetAsync(url);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ApiResponse<PagedResult<T>>>())!.Data!;
        }

        [Fact]
        public async Task AStudentWithoutOrders_GetsAnEmptyPage_NotANotFound()
        {
            await LoginExistingUserAsync("student@example.com", Password);

            var page = await GetPage<OrderDTO>("/api/orders");

            page.Items.Should().BeEmpty();
            page.TotalItems.Should().Be(0);
            page.PageIndex.Should().Be(1);
            page.PageSize.Should().Be(10);
        }

        [Fact]
        public async Task Orders_ArePagedWithoutLosingOrRepeatingRows_EvenWhenNoneWasPaid()
        {
            await LoginExistingUserAsync("student@example.com", Password);
            var sameMoment = DateTime.UtcNow;

            await ExecuteDbContextAsync(async db =>
            {
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = await db.Set<Course>().FirstAsync();
                for (var i = 0; i < 5; i++)
                {
                    // Never paid and created at the same moment: only the tie-breaker can keep the pages stable
                    var order = new Order(Guid.NewGuid(), Commission.Create(0.2m, 100m), student.UserID, course.CourseID, sameMoment);
                    order.Cancel();
                    db.Set<Order>().Add(order);
                }
                await db.SaveChangesAsync();
            });

            var seen = new List<Guid>();
            for (var pageIndex = 1; pageIndex <= 3; pageIndex++)
            {
                var page = await GetPage<OrderDTO>($"/api/orders?pageIndex={pageIndex}&pageSize=2");
                page.TotalItems.Should().Be(5);
                page.TotalPages.Should().Be(3);
                seen.AddRange(page.Items.Select(o => o.OrderID));
            }

            seen.Should().HaveCount(5).And.OnlyHaveUniqueItems();
        }

        [Fact]
        public async Task TheStatusFilter_AppliesToTheTotalToo()
        {
            await LoginExistingUserAsync("student@example.com", Password);
            await ExecuteDbContextAsync(async db =>
            {
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = await db.Set<Course>().FirstAsync();
                var cancelled = new Order(Guid.NewGuid(), Commission.Create(0.2m, 100m), student.UserID, course.CourseID, null);
                cancelled.Cancel();
                db.Set<Order>().Add(cancelled);
                await db.SaveChangesAsync();
            });

            var cancelledOnly = await GetPage<OrderDTO>("/api/orders?status=Cancelled");
            var paidOnly = await GetPage<OrderDTO>("/api/orders?status=Pending");

            cancelledOnly.TotalItems.Should().Be(1);
            paidOnly.TotalItems.Should().Be(0);
        }

        [Fact]
        public async Task Enrollments_ReportTheirTotal()
        {
            await LoginExistingUserAsync("student@example.com", Password);
            var courses = await ExecuteDbContextAsync(async db =>
            {
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var ids = await db.Set<Course>().Select(c => c.CourseID).ToListAsync();
                foreach (var id in ids)
                    db.Set<Enrollment>().Add(new Enrollment(Guid.NewGuid(), student.UserID, id, null));
                await db.SaveChangesAsync();
                return ids.Count;
            });
            courses.Should().BeGreaterThan(1);

            var first = await GetPage<EnrollmentDTO>("/api/enrollments?pageSize=1");

            first.Items.Should().HaveCount(1);
            first.TotalItems.Should().Be(courses);
            first.TotalPages.Should().Be(courses);
            first.HasNextPage.Should().BeTrue();
        }

        [Fact]
        public async Task Reviews_ReportTheirTotal_ForVisitorsToo()
        {
            var courseId = await ExecuteDbContextAsync(async db =>
            {
                var course = await db.Set<Course>().FirstAsync();
                var authors = await db.Set<User>().Select(u => u.UserID).Take(3).ToListAsync();
                authors.Should().HaveCount(3);
                foreach (var author in authors)
                    db.Set<Domain.CourseManagement.Entity.CourseReview>().Add(
                        new Domain.CourseManagement.Entity.CourseReview(course.CourseID, author, 5f, "A review"));
                await db.SaveChangesAsync();
                return course.CourseID;
            });

            var response = await Factory.CreateClient().GetAsync($"/api/courses/{courseId}/reviews?pageSize=2");
            var page = (await response.Content.ReadFromJsonAsync<ApiResponse<PagedResult<CourseReviewDTO>>>())!.Data!;

            page.Items.Should().HaveCount(2);
            page.TotalItems.Should().Be(3);
            page.TotalPages.Should().Be(2);
        }

        [Fact]
        public async Task Complaints_ReportTheirTotal()
        {
            await LoginExistingUserAsync("admin@example.com", Password);

            var page = await GetPage<ComplaintDTO>("/api/courses/complaints");

            page.PageIndex.Should().Be(1);
            page.TotalItems.Should().BeGreaterThanOrEqualTo(0);
            page.Items.Count.Should().BeLessThanOrEqualTo(page.PageSize);
        }
    }
}
