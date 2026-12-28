using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using API.Models.Orders;
using Application.Features.Reminders;
using Domain.AcademicManagement.Aggregate;
using Domain.AuditManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Aggregate;
using FluentAssertions;
using Mediation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>Resume position, free preview, notes, teacher coupons and study reminders.</summary>
    public class LearningFeaturesTests : IntegrationTestBase
    {
        public LearningFeaturesTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private record Seeded(Guid CourseId, Guid ChapterId, Guid FreeLesson, Guid PaidLesson);

        private Task<Seeded> PublishedCourseAsync() => ExecuteDbContextAsync(async db =>
        {
            var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
            var course = new Course(Guid.NewGuid(), "Learning", "About", 10000m, "t.jpg", "lf-" + Guid.NewGuid().ToString("N")[..6], "none", "learn",
                teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
            var chapter = course.AddChapter("Chapter", "Basics", 1);
            var free = chapter.AddLesson("Free", "o", "d", "https://example.com/free.mp4");
            var paid = chapter.AddLesson("Paid", "o", "d", "https://example.com/paid.mp4");
            course.MarkAsPublished(DateTime.UtcNow);
            db.Set<Course>().Add(course);
            await db.SaveChangesAsync();
            await db.Set<Lesson>().Where(l => l.LessonID == free.LessonID).ExecuteUpdateAsync(u => u.SetProperty(l => l.IsPreview, true));
            return new Seeded(course.CourseID, chapter.ChapterID, free.LessonID, paid.LessonID);
        });

        private Task<Guid> EnrollAsync(Guid courseId) => ExecuteDbContextAsync(async db =>
        {
            var studentId = await db.Set<User>().Where(u => u.Email == "student@example.com").Select(u => u.UserID).SingleAsync();
            var enrollment = new Enrollment(Guid.NewGuid(), studentId, courseId, null);
            db.Set<Enrollment>().Add(enrollment);
            await db.SaveChangesAsync();
            return enrollment.EnrollmentID;
        });

        private Task<HttpClient> StudentAsync() => CreateAuthenticatedClientAsync("student@example.com", "Password123!");

        private Task<HttpClient> TeacherAsync() => CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");

        private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
        {
            var body = await response.Content.ReadAsStringAsync();
            response.IsSuccessStatusCode.Should().BeTrue(body);
            return JsonDocument.Parse(body).RootElement.GetProperty("data");
        }

        [Fact]
        public async Task TheVideoPositionIsKept_WithoutFillingTheAuditTrail()
        {
            var course = await PublishedCourseAsync();
            var enrollmentId = await EnrollAsync(course.CourseId);
            var student = await StudentAsync();
            object At(int seconds) => new { EnrollmentID = enrollmentId, ChapterID = course.ChapterId, LessonID = course.PaidLesson, PositionSeconds = seconds };

            await DataOk(student.PostAsJsonAsync("/api/enrollments/progress/lesson", At(42)));
            var audited = await ExecuteDbContextAsync(db => db.Set<AuditLog>().CountAsync());
            await DataOk(student.PostAsJsonAsync("/api/enrollments/progress/lesson", At(57)));
            (await ExecuteDbContextAsync(db => db.Set<AuditLog>().CountAsync())).Should().Be(audited);
            (await student.PostAsJsonAsync("/api/enrollments/progress/lesson", At(-1))).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var detail = await DataAsync(await student.GetAsync($"/api/enrollments/{enrollmentId}"));
            var lesson = detail.GetProperty("courseProgress").GetProperty("chapterProgresses")[0].GetProperty("lessonProgresses")[0];
            lesson.GetProperty("lastPositionSeconds").GetInt32().Should().Be(57);
            lesson.GetProperty("isCompleted").GetBoolean().Should().BeFalse();
        }

        private static async Task DataOk(Task<HttpResponseMessage> call)
        {
            var response = await call;
            response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task AVisitorWatchesOnlyTheFreeLessons_AndADraftChangesNothingUntilApproved()
        {
            var course = await PublishedCourseAsync();
            var visitor = Factory.CreateClient();

            var lessons = await DataAsync(await visitor.GetAsync($"/api/courses/{course.CourseId}/preview"));
            lessons.EnumerateArray().Select(l => l.GetProperty("lessonID").GetGuid()).Should().Equal(course.FreeLesson);

            var teacher = await TeacherAsync();
            await DataOk(teacher.PostAsync($"/api/courses/{course.CourseId}/draft", null));
            var draftLesson = await ExecuteDbContextAsync(db => db.Set<Lesson>().Where(l => l.SourceLessonID == course.FreeLesson).Select(l => l.LessonID).SingleAsync());
            var edit = new { Title = "Free", Objectives = "o", Description = "d", VideoUrl = "https://example.com/free.mp4" };

            // The copy is free too, and leaving the flag out keeps it that way
            await DataOk(teacher.PutAsJsonAsync($"/api/courses/{course.CourseId}/lessons/{draftLesson}", edit));
            (await ExecuteDbContextAsync(db => db.Set<Lesson>().Where(l => l.LessonID == draftLesson).Select(l => l.IsPreview).SingleAsync())).Should().BeTrue();

            await DataOk(teacher.PutAsJsonAsync($"/api/courses/{course.CourseId}/lessons/{draftLesson}",
                new { edit.Title, edit.Objectives, edit.Description, edit.VideoUrl, IsPreview = false }));
            (await DataAsync(await visitor.GetAsync($"/api/courses/{course.CourseId}/preview"))).GetArrayLength().Should().Be(1);
        }

        [Fact]
        public async Task ATeacherImportsQuizzesFromAFile_AllOrNothing()
        {
            var course = await PublishedCourseAsync();
            var teacher = await TeacherAsync();
            await DataOk(teacher.PostAsync($"/api/courses/{course.CourseId}/draft", null));
            var lesson = await ExecuteDbContextAsync(db => db.Set<Lesson>().Where(l => l.SourceLessonID == course.PaidLesson).Select(l => l.LessonID).SingleAsync());

            Task<HttpResponseMessage> Import(string csv) => teacher.PostAsync($"/api/courses/{course.CourseId}/lessons/{lesson}/quizzes/import",
                new MultipartFormDataContent { { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(csv)), "file", "quiz.csv" } });
            Task<int> CountAsync() => ExecuteDbContextAsync(db => db.Set<Quiz>().CountAsync(q => q.LessonID == lesson));

            (await Import("question,type,options,answers\nOk?,single,a|b,a\nBad?,single,a|b,z")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await CountAsync()).Should().Be(0);

            (await DataAsync(await Import("question,type,options,answers\nOk?,single,a|b,a\nRound?,truefalse,,true"))).GetInt32().Should().Be(2);
            (await CountAsync()).Should().Be(2);
        }

        [Fact]
        public async Task NotesAreThePrivateOnesOfTheStudent()
        {
            var course = await PublishedCourseAsync();
            await EnrollAsync(course.CourseId);
            var student = await StudentAsync();
            var url = $"/api/courses/{course.CourseId}/lessons/{course.PaidLesson}/notes";

            var created = await student.PostAsJsonAsync(url, new { Body = "Remember this", AtSecond = 30 });
            var id = (await DataAsync(created)).GetGuid();
            await DataOk(student.PutAsJsonAsync($"/api/notes/{id}", new { Body = "Remember that", AtSecond = 31 }));
            (await DataAsync(await student.GetAsync(url)))[0].GetProperty("body").GetString().Should().Be("Remember that");
            (await student.GetStringAsync("/api/user/me/export")).Should().Contain("Remember that");

            var (token, _) = await AuthenticateAsync("noteother@example.com", phone: "0987000111");
            token.Should().NotBeEmpty();
            (await Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Client.DeleteAsync($"/api/notes/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

            await DataOk(student.DeleteAsync($"/api/notes/{id}"));
            (await DataAsync(await student.GetAsync(url))).GetArrayLength().Should().Be(0);
        }

        private Task<Order> OrderOfAsync(Guid courseId) =>
            ExecuteDbContextAsync(db => db.Set<Order>().AsNoTracking().SingleAsync(o => o.CourseID == courseId));

        [Fact]
        public async Task ATeachersCouponComesOutOfTheTeachersShare_AndWorksOncePerStudent()
        {
            var first = await PublishedCourseAsync();
            var second = await PublishedCourseAsync();
            var teacher = await TeacherAsync();
            var other = await CreateAuthenticatedClientAsync("teacher2@example.com", "Password123!");
            var request = new { CourseID = first.CourseId, Code = "HALF", DiscountPercent = 50, StartDate = DateTime.UtcNow.AddMinutes(-1), ExpiredDate = DateTime.UtcNow.AddDays(3), MaxUsage = 5 };

            (await other.PostAsJsonAsync("/api/teacher/coupons", request)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            var couponId = (await DataAsync(await teacher.PostAsJsonAsync("/api/teacher/coupons", request))).GetGuid();
            (await DataAsync(await teacher.GetAsync("/api/teacher/coupons"))).GetArrayLength().Should().Be(1);
            (await other.PutAsJsonAsync($"/api/teacher/coupons/{couponId}/status", new { IsActive = false })).StatusCode.Should().Be(HttpStatusCode.NotFound);

            var student = await StudentAsync();
            await DataOk(student.PostAsJsonAsync("/api/orders", new CreateOrderRequestDto { CourseId = first.CourseId, SelectedCouponIds = new List<Guid> { couponId } }));
            var order = await OrderOfAsync(first.CourseId);
            order.PlatformAmount.Should().Be(1500m); // 15% of the full price
            order.TeacherAmount.Should().Be(3500m);

            // A platform coupon good for any course, with uses left, still works only once for this student
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            await DataOk(admin.PostAsJsonAsync("/api/admin/coupons", new { Code = "ONCE", Description = "d", DiscountAmount = 1000m, request.StartDate, request.ExpiredDate, MaxUsage = 5 }));
            var once = await ExecuteDbContextAsync(db => db.Set<Coupon>().Where(c => c.Code == "ONCE").Select(c => c.CouponID).SingleAsync());
            var third = await PublishedCourseAsync();
            foreach (var course in new[] { second, third })
                await DataOk(student.PostAsJsonAsync("/api/orders", new CreateOrderRequestDto { CourseId = course.CourseId, SelectedCouponIds = new List<Guid> { once } }));

            (await OrderOfAsync(second.CourseId)).TotalAmount.Should().Be(9000m);
            (await OrderOfAsync(third.CourseId)).TotalAmount.Should().Be(10000m);
        }

        private async Task<int> SendRemindersAsync()
        {
            using var scope = Factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SendStudyRemindersCommand());
        }

        [Fact]
        public async Task AnIdleStudentIsRemindedOnce_UnlessTheyTurnedRemindersOff()
        {
            var course = await PublishedCourseAsync();
            var enrollmentId = await EnrollAsync(course.CourseId);
            Task IdleAsync() => ExecuteDbContextAsync(db => db.Set<Enrollment>().Where(e => e.EnrollmentID == enrollmentId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.EnrolledAt, DateTime.UtcNow.AddDays(-10))
                    .SetProperty(e => e.LastReminderAt, (DateTime?)null)));

            (await SendRemindersAsync()).Should().Be(0); // just enrolled

            await IdleAsync();
            var student = await StudentAsync();
            await DataOk(student.PutAsync("/api/user/me/study-reminders?enabled=false", null));
            (await SendRemindersAsync()).Should().Be(0);

            await DataOk(student.PutAsync("/api/user/me/study-reminders?enabled=true", null));
            (await SendRemindersAsync()).Should().Be(1);
            (await SendRemindersAsync()).Should().Be(0);
        }
    }
}
