using System;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>Students ask under a lesson, the teacher answers, and the conversation survives new versions of the course.</summary>
    public class LessonDiscussionTests : IntegrationTestBase
    {
        public LessonDiscussionTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private record Setup(Guid CourseId, Guid LessonId);

        private async Task<Setup> CreateCourseAsync()
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var course = new Course(Guid.NewGuid(), "Talkative", "About", 10000m, "t.jpg", "talk-" + Guid.NewGuid().ToString("N")[..6], "none", "learn",
                    teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                var lesson = course.AddChapter("Chapter", "Basics", 1).AddLesson("A", "o", "d", "https://example.com/a.mp4");
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);
                db.Set<Enrollment>().Add(new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null));
                await db.SaveChangesAsync();
                return new Setup(course.CourseID, lesson.LessonID);
            });
        }

        [Fact]
        public async Task AStudentAsks_TheTeacherAnswers_BothAreTold_AndStrangersAreKeptOut()
        {
            var s = await CreateCourseAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var stranger = await CreateAuthenticatedClientAsync("teacher2@example.com", "Password123!");
            var url = $"/api/courses/{s.CourseId}/lessons/{s.LessonId}/questions";

            (await student.PostAsJsonAsync(url, new { Body = "  " })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var asked = await student.PostAsJsonAsync(url, new { Body = "Why is the sky blue?" });
            asked.StatusCode.Should().Be(HttpStatusCode.OK, await asked.Content.ReadAsStringAsync());
            var questionId = (await asked.Content.ReadFromJsonAsync<API.Models.Common.ApiResponse<Guid>>())!.Data;

            // The teacher answers, the student follows up
            (await teacher.PostAsJsonAsync($"/api/questions/{questionId}/answers", new { Body = "Rayleigh scattering." })).StatusCode.Should().Be(HttpStatusCode.OK);
            (await student.PostAsJsonAsync($"/api/questions/{questionId}/answers", new { Body = "Thanks!" })).StatusCode.Should().Be(HttpStatusCode.OK);

            using var list = JsonDocument.Parse(await student.GetStringAsync(url));
            var question = list.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().Single();
            question.GetProperty("body").GetString().Should().Be("Why is the sky blue?");
            question.GetProperty("studentName").GetString().Should().Be("Student User");
            var answers = question.GetProperty("answers").EnumerateArray().ToList();
            answers.Select(a => a.GetProperty("fromTeacher").GetBoolean()).Should().Equal(true, false);

            (await ExecuteDbContextAsync(async db =>
            {
                var ids = await db.Set<User>().Where(u => u.Email == "teacher@example.com" || u.Email == "student@example.com").Select(u => new { u.UserID, u.Email }).ToListAsync();
                var teacherId = ids.Single(i => i.Email == "teacher@example.com").UserID;
                var studentId = ids.Single(i => i.Email == "student@example.com").UserID;
                var titles = await db.Set<Domain.NotificationManagement.Aggregate.Notification>()
                    .Where(n => n.UserID == teacherId || n.UserID == studentId).Select(n => n.Title).ToListAsync();
                return titles.Contains("A student asked a question") && titles.Contains("Your question was answered");
            })).Should().BeTrue();

            // Somebody who is neither the teacher nor a student of the course cannot read or write
            (await stranger.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await stranger.PostAsJsonAsync($"/api/questions/{questionId}/answers", new { Body = "hi" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            // The teacher does not ask; an unknown lesson is not found
            (await teacher.PostAsJsonAsync(url, new { Body = "me?" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await student.GetAsync($"/api/courses/{s.CourseId}/lessons/{Guid.NewGuid()}/questions")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task TheConversation_IsTheSameInTheNewVersionOfTheLesson()
        {
            var s = await CreateCourseAsync();
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var admin = await CreateAuthenticatedClientAsync("admin@example.com", "Password123!");
            (await student.PostAsJsonAsync($"/api/courses/{s.CourseId}/lessons/{s.LessonId}/questions", new { Body = "Question on version one" })).StatusCode.Should().Be(HttpStatusCode.OK);

            (await teacher.PostAsync($"/api/courses/{s.CourseId}/draft", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await teacher.PostAsync($"/api/courses/{s.CourseId}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await admin.PostAsJsonAsync("/api/courses/review", new { CourseID = s.CourseId, AdminNote = "ok" })).StatusCode.Should().Be(HttpStatusCode.OK);
            var copy = await ExecuteDbContextAsync(db => db.Set<Lesson>().Where(l => l.SourceLessonID == s.LessonId).Select(l => l.LessonID).SingleAsync());

            // The teacher looks at the lesson of the version on sale and still sees the question asked on the first one
            using var list = JsonDocument.Parse(await teacher.GetStringAsync($"/api/courses/{s.CourseId}/lessons/{copy}/questions"));
            list.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().Single()
                .GetProperty("body").GetString().Should().Be("Question on version one");
        }
    }
}
