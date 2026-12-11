using System;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Domain.EnrollmentManagement.Entity;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Aggregate;
using Domain.OrderManagement.Enum;
using Domain.OrderManagement.ValueObject;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>A student asks for their money back; an administrator returns it and the course goes back.</summary>
    public class RefundTests : IntegrationTestBase
    {
        public RefundTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private record Setup(Guid OrderId, Guid EnrollmentId, Guid CourseId);

        /// <summary>A paid order and its enrollment; <paramref name="doneLessons"/> of the two lessons are finished.</summary>
        private async Task<Setup> CreatePaidOrderAsync(int doneLessons, DateTime? paidAt = null)
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = new Course(Guid.NewGuid(), "Refundable", "About", 10000m, "t.jpg", "refund-" + Guid.NewGuid().ToString("N")[..6], "none", "learn",
                    teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                var chapter = course.AddChapter("Chapter", "Basics", 1);
                var lessons = new[] { chapter.AddLesson("A", "o", "d", "https://example.com/a.mp4"), chapter.AddLesson("B", "o", "d", "https://example.com/b.mp4") };
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);

                var order = new Order(Guid.NewGuid(), Commission.Create(Order.PLATFORM_COMMISSION_RATE, 10000m), student.UserID, course.CourseID, null);
                order.StudentPaid(paidAt ?? DateTime.UtcNow);
                order.ClearDomainEvents(); // the enrollment is added by hand below
                db.Set<Order>().Add(order);

                var enrollment = new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null);
                var chapterProgress = enrollment.CourseProgress.AddChapterProgress(chapter.ChapterID);
                foreach (var lesson in lessons)
                {
                    var progress = chapterProgress.AddLessonProgress(lesson.LessonID);
                    if (doneLessons-- > 0)
                        progress.MarkCompleted();
                }
                var structure = new CourseStructure(new System.Collections.Generic.Dictionary<Guid, System.Collections.Generic.IReadOnlyDictionary<Guid, System.Collections.Generic.IReadOnlySet<Guid>>>
                {
                    [chapter.ChapterID] = lessons.ToDictionary(l => l.LessonID, l => (System.Collections.Generic.IReadOnlySet<Guid>)new System.Collections.Generic.HashSet<Guid>())
                });
                enrollment.CourseProgress.RecalculateCompletion(structure);
                db.Set<Enrollment>().Add(enrollment);

                await db.SaveChangesAsync();
                return new Setup(order.OrderID, enrollment.EnrollmentID, course.CourseID);
            });
        }

        [Fact]
        public async Task AStudentAsks_TheAdminApproves_TheOrderIsRefunded_AndTheCourseGoesBack()
        {
            var s = await CreatePaidOrderAsync(doneLessons: 0);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");

            var asked = await student.PostAsJsonAsync($"/api/orders/{s.OrderId}/refund-request", new { Reason = "Not what I expected" });
            asked.StatusCode.Should().Be(HttpStatusCode.OK, await asked.Content.ReadAsStringAsync());

            // Once per order
            (await student.PostAsJsonAsync($"/api/orders/{s.OrderId}/refund-request", new { Reason = "again" })).StatusCode.Should().Be(HttpStatusCode.Conflict);

            using var worklist = JsonDocument.Parse(await admin.GetStringAsync("/api/v2/admin/refunds?status=Pending"));
            var request = worklist.RootElement.GetProperty("data").GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("orderID").GetGuid() == s.OrderId);
            request.GetProperty("amount").GetDecimal().Should().Be(10000m);
            request.GetProperty("courseTitle").GetString().Should().Be("Refundable");
            var id = request.GetProperty("refundRequestID").GetGuid();

            // The reference is required; with it the request is settled
            (await admin.PostAsJsonAsync($"/api/v2/admin/refunds/{id}/approve", new { Note = "" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var approved = await admin.PostAsJsonAsync($"/api/v2/admin/refunds/{id}/approve", new { Note = "TRANSFER-123" });
            approved.StatusCode.Should().Be(HttpStatusCode.OK, await approved.Content.ReadAsStringAsync());
            (await admin.PostAsJsonAsync($"/api/v2/admin/refunds/{id}/reject", new { Note = "late" })).StatusCode.Should().Be(HttpStatusCode.Conflict);

            (await ExecuteDbContextAsync(db => db.Set<Order>().Where(o => o.OrderID == s.OrderId).Select(o => o.Status).SingleAsync())).Should().Be(OrderStatus.Refunded);
            (await ExecuteDbContextAsync(db => db.Set<Enrollment>().AnyAsync(e => e.EnrollmentID == s.EnrollmentId))).Should().BeFalse();
            (await student.GetAsync($"/api/enrollments/{s.EnrollmentId}")).StatusCode.Should().NotBe(HttpStatusCode.OK);

            // The sale no longer counts as revenue; the teacher sees it as refunded
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            using var summary = JsonDocument.Parse(await teacher.GetStringAsync("/api/statistics/teacher/summary"));
            var summaryData = summary.RootElement.GetProperty("data");
            summaryData.GetProperty("refundedOrders").GetInt32().Should().Be(1);
            summaryData.GetProperty("refundedAmount").GetDecimal().Should().Be(8500m);
            summaryData.GetProperty("totalRevenue").GetDecimal().Should().Be(0m);

            using var mine = JsonDocument.Parse(await student.GetStringAsync("/api/refund-requests/mine"));
            mine.RootElement.GetProperty("data").EnumerateArray().Single().GetProperty("status").GetString().Should().Be("Approved");
        }

        [Fact]
        public async Task ARefundWaitingForADecision_BlocksTheCertificate()
        {
            var s = await CreatePaidOrderAsync(doneLessons: 2);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            await ExecuteDbContextAsync(async db =>
            {
                var studentId = await db.Set<User>().Where(u => u.Email == "student@example.com").Select(u => u.UserID).SingleAsync();
                db.Set<RefundRequest>().Add(new RefundRequest(s.OrderId, studentId, s.CourseId, 10000m, "pending", DateTime.UtcNow));
                await db.SaveChangesAsync();
                return 0;
            });

            var issued = await student.PostAsync($"/api/enrollments/{s.EnrollmentId}/certificate", null);
            issued.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await issued.Content.ReadAsStringAsync()).Should().Contain("refund");
        }

        [Fact]
        public async Task RefundingOneOrder_KeepsTheCourse_WhenTheStudentPaidForItAgain()
        {
            var s = await CreatePaidOrderAsync(doneLessons: 0);
            await ExecuteDbContextAsync(async db =>
            {
                var studentId = await db.Set<User>().Where(u => u.Email == "student@example.com").Select(u => u.UserID).SingleAsync();
                var second = new Order(Guid.NewGuid(), Commission.Create(Order.PLATFORM_COMMISSION_RATE, 10000m), studentId, s.CourseId, null);
                second.StudentPaid(DateTime.UtcNow);
                second.ClearDomainEvents();
                db.Set<Order>().Add(second);
                await db.SaveChangesAsync();
                return 0;
            });
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");

            (await student.PostAsJsonAsync($"/api/orders/{s.OrderId}/refund-request", new { Reason = "bought twice" })).StatusCode.Should().Be(HttpStatusCode.OK);
            var id = await ExecuteDbContextAsync(db => db.Set<RefundRequest>().Where(r => r.OrderID == s.OrderId).Select(r => r.RefundRequestID).SingleAsync());
            (await admin.PostAsJsonAsync($"/api/v2/admin/refunds/{id}/approve", new { Note = "TRANSFER-9" })).StatusCode.Should().Be(HttpStatusCode.OK);

            (await ExecuteDbContextAsync(db => db.Set<Order>().Where(o => o.OrderID == s.OrderId).Select(o => o.Status).SingleAsync())).Should().Be(OrderStatus.Refunded);
            (await ExecuteDbContextAsync(db => db.Set<Enrollment>().AnyAsync(e => e.EnrollmentID == s.EnrollmentId))).Should().BeTrue();
        }

        [Fact]
        public async Task ARefusedRequest_LeavesTheCourseWithTheStudent()
        {
            var s = await CreatePaidOrderAsync(doneLessons: 0);
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");

            (await student.PostAsJsonAsync($"/api/orders/{s.OrderId}/refund-request", new { Reason = "changed my mind" })).StatusCode.Should().Be(HttpStatusCode.OK);
            var id = await ExecuteDbContextAsync(db => db.Set<RefundRequest>().Where(r => r.OrderID == s.OrderId).Select(r => r.RefundRequestID).SingleAsync());

            (await admin.PostAsJsonAsync($"/api/v2/admin/refunds/{id}/reject", new { Note = "Policy does not cover this" })).StatusCode.Should().Be(HttpStatusCode.OK);

            (await ExecuteDbContextAsync(db => db.Set<Order>().Where(o => o.OrderID == s.OrderId).Select(o => o.Status).SingleAsync())).Should().Be(OrderStatus.Paid);
            (await ExecuteDbContextAsync(db => db.Set<Enrollment>().AnyAsync(e => e.EnrollmentID == s.EnrollmentId))).Should().BeTrue();
        }

        [Fact]
        public async Task ARefundIsRefused_WhenTheWindowIsOver_OrTheStudentHasDoneTooMuch_OrItIsNotTheirOrder()
        {
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            var old = await CreatePaidOrderAsync(doneLessons: 0, paidAt: DateTime.UtcNow.AddDays(-30));
            (await student.PostAsJsonAsync($"/api/orders/{old.OrderId}/refund-request", new { Reason = "late" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var far = await CreatePaidOrderAsync(doneLessons: 2);
            (await student.PostAsJsonAsync($"/api/orders/{far.OrderId}/refund-request", new { Reason = "done it all" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var fresh = await CreatePaidOrderAsync(doneLessons: 0);
            (await student.PostAsJsonAsync($"/api/orders/{fresh.OrderId}/refund-request", new { Reason = " " })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Not their order: it does not exist for them. And students do not see the admin worklist.
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            (await student.GetAsync("/api/v2/admin/refunds")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var other = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            (await other.PostAsJsonAsync($"/api/orders/{fresh.OrderId}/refund-request", new { Reason = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }
}
