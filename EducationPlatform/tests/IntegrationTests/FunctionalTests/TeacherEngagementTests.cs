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
using Domain.NotificationManagement.Aggregate;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>What a teacher can do for their students: answer reviews, moderate the Q&amp;A, announce to the whole course.</summary>
    public class TeacherEngagementTests : IntegrationTestBase
    {
        public TeacherEngagementTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private record Setup(Guid CourseId, Guid LessonId);

        private async Task<Setup> CreateCourseWithStudentAsync(params string[] studentEmails)
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var teacher = await db.Set<User>().FirstAsync(u => u.Email == "teacher@example.com");
                var course = new Course(Guid.NewGuid(), "Engaging", "About", 10000m, "t.jpg", "eng-" + Guid.NewGuid().ToString("N")[..6], "none", "learn",
                    teacher.UserID, (await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID, DateTime.UtcNow);
                var lesson = course.AddChapter("Chapter", "Basics", 1).AddLesson("A", "o", "d", "https://example.com/a.mp4");
                course.MarkAsPublished(DateTime.UtcNow);
                db.Set<Course>().Add(course);
                foreach (var email in studentEmails)
                {
                    var student = await db.Set<User>().FirstAsync(u => u.Email == email);
                    db.Set<Enrollment>().Add(new Enrollment(Guid.NewGuid(), student.UserID, course.CourseID, null));
                }
                await db.SaveChangesAsync();
                return new Setup(course.CourseID, lesson.LessonID);
            });
        }

        // ---------------------------------------------------------------- review replies

        [Fact]
        public async Task TheTeacher_AnswersAReview_InPublic_AndOnlyTheTeacherOfTheCourseCan()
        {
            var s = await CreateCourseWithStudentAsync("student@example.com");
            var reviewId = await ExecuteDbContextAsync(async db =>
            {
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var review = new CourseReview(s.CourseId, student.UserID, 4, "Good but fast");
                db.Set<CourseReview>().Add(review);
                await db.SaveChangesAsync();
                return review.Id;
            });
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var other = await CreateAuthenticatedClientAsync("teacher2@example.com", "Password123!");
            var student2 = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var url = $"/api/courses/{s.CourseId}/reviews/{reviewId}/reply";

            (await other.PutAsJsonAsync(url, new { Body = "mine" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await student2.PutAsJsonAsync(url, new { Body = "mine" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await teacher.PutAsJsonAsync(url, new { Body = " " })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await teacher.PutAsJsonAsync($"/api/courses/{s.CourseId}/reviews/{Guid.NewGuid()}/reply", new { Body = "x" })).StatusCode.Should().Be(HttpStatusCode.NotFound);

            (await teacher.PutAsJsonAsync(url, new { Body = "Thanks, I will slow down." })).StatusCode.Should().Be(HttpStatusCode.OK);

            using (var list = JsonDocument.Parse(await Client.GetStringAsync($"/api/courses/{s.CourseId}/reviews")))
            {
                var review = list.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().Single();
                review.GetProperty("teacherReply").GetString().Should().Be("Thanks, I will slow down.");
            }

            (await teacher.DeleteAsync(url)).StatusCode.Should().Be(HttpStatusCode.OK);
            using var after = JsonDocument.Parse(await Client.GetStringAsync($"/api/courses/{s.CourseId}/reviews"));
            after.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().Single()
                .GetProperty("teacherReply").ValueKind.Should().Be(JsonValueKind.Null);
        }

        // ---------------------------------------------------------------- Q&A moderation

        [Fact]
        public async Task PrivateQuestions_AreSeenOnlyByTheAskerAndTheTeacher_AndATakenDownQuestionDisappears()
        {
            await AuthenticateAsync("second@example.com", "Password123!", "Second Student", "0966666666");
            var s = await CreateCourseWithStudentAsync("student@example.com", "second@example.com");
            var asker = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            var peer = await CreateAuthenticatedClientAsync("second@example.com", "Password123!");
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var url = $"/api/courses/{s.CourseId}/lessons/{s.LessonId}/questions";

            var privateAsked = await asker.PostAsJsonAsync(url, new { Body = "A secret doubt", IsPrivate = true });
            var privateId = (await privateAsked.Content.ReadFromJsonAsync<API.Models.Common.ApiResponse<Guid>>())!.Data;
            var publicId = (await (await asker.PostAsJsonAsync(url, new { Body = "A public one" })).Content.ReadFromJsonAsync<API.Models.Common.ApiResponse<Guid>>())!.Data;

            async Task<string[]> BodiesAsync(System.Net.Http.HttpClient who)
            {
                using var doc = JsonDocument.Parse(await who.GetStringAsync(url));
                return doc.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().Select(i => i.GetProperty("body").GetString()!).OrderBy(b => b).ToArray();
            }

            (await BodiesAsync(peer)).Should().Equal("A public one");
            (await BodiesAsync(asker)).Should().Equal("A public one", "A secret doubt");
            (await BodiesAsync(teacher)).Should().Equal("A public one", "A secret doubt");

            // Somebody else cannot take it down; the asker can; the teacher still sees it (flagged) and can put it back
            (await peer.PostAsync($"/api/questions/{publicId}/hide", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await asker.PostAsync($"/api/questions/{publicId}/hide", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await BodiesAsync(peer)).Should().BeEmpty();
            (await BodiesAsync(asker)).Should().Equal("A secret doubt");
            (await BodiesAsync(teacher)).Should().HaveCount(2);
            (await teacher.PostAsJsonAsync($"/api/questions/{publicId}/answers", new { Body = "too late" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await asker.PostAsync($"/api/questions/{publicId}/restore", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await teacher.PostAsync($"/api/questions/{publicId}/restore", null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await BodiesAsync(peer)).Should().Equal("A public one");

            // The best answer: it has to be an answer of that question; the asker or the teacher chooses
            var answerId = (await (await teacher.PostAsJsonAsync($"/api/questions/{privateId}/answers", new { Body = "Here is why" })).Content
                .ReadFromJsonAsync<API.Models.Common.ApiResponse<Guid>>())!.Data;
            (await peer.PutAsJsonAsync($"/api/questions/{publicId}/best-answer", new { AnswerID = answerId })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await asker.PutAsJsonAsync($"/api/questions/{publicId}/best-answer", new { AnswerID = answerId })).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await asker.PutAsJsonAsync($"/api/questions/{privateId}/best-answer", new { AnswerID = answerId })).StatusCode.Should().Be(HttpStatusCode.OK);

            using var after = JsonDocument.Parse(await asker.GetStringAsync(url));
            after.RootElement.GetProperty("data").GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("body").GetString() == "A secret doubt").GetProperty("bestAnswerID").GetGuid().Should().Be(answerId);
        }

        // ---------------------------------------------------------------- announcements

        [Fact]
        public async Task AnAnnouncement_ReachesAllStudentsInOneBatch_AndTheCourseCannotBeAnnouncedToTwiceInARow_WhateverTheTitle()
        {
            await AuthenticateAsync("second@example.com", "Password123!", "Second Student", "0966666666");
            var s = await CreateCourseWithStudentAsync("student@example.com", "second@example.com");
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var url = $"/api/courses/{s.CourseId}/announcements";

            var sent = await teacher.PostAsJsonAsync(url, new { Title = "First", Message = "hello all" });
            (await sent.Content.ReadFromJsonAsync<API.Models.Common.ApiResponse<int>>())!.Data.Should().Be(2);
            (await ExecuteDbContextAsync(db => db.Set<Notification>().CountAsync(n => n.Title.Contains("First")))).Should().Be(2);

            // A different title does not get around the limit; once the gap has passed it works again
            (await teacher.PostAsJsonAsync(url, new { Title = "Second", Message = "more" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
            await ExecuteDbContextAsync(async db =>
            {
                await db.Database.ExecuteSqlRawAsync("UPDATE \"Courses\" SET \"LastAnnouncementAt\" = now() - interval '11 minutes' WHERE \"CourseID\" = {0}", s.CourseId);
                return 0;
            });
            (await teacher.PostAsJsonAsync(url, new { Title = "Second", Message = "more" })).StatusCode.Should().Be(HttpStatusCode.OK);

            // Another teacher's course with the same name is not affected by this one
            var other = await CreateCourseWithStudentAsync("student@example.com");
            (await teacher.PostAsJsonAsync($"/api/courses/{other.CourseId}/announcements", new { Title = "First", Message = "hi" })).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task AnAnnouncement_ReachesEveryStudentOfTheCourse_ButNotSomeoneElsesCourse_AndNotTwiceInARow()
        {
            await AuthenticateAsync("second@example.com", "Password123!", "Second Student", "0966666666");
            var s = await CreateCourseWithStudentAsync("student@example.com");
            var teacher = await CreateAuthenticatedClientAsync("teacher@example.com", "Password123!");
            var other = await CreateAuthenticatedClientAsync("teacher2@example.com", "Password123!");
            var url = $"/api/courses/{s.CourseId}/announcements";

            (await other.PostAsJsonAsync(url, new { Title = "Hi", Message = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await teacher.PostAsJsonAsync(url, new { Title = "", Message = "x" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var sent = await teacher.PostAsJsonAsync(url, new { Title = "New lesson", Message = "Lesson 2 is online" });
            sent.StatusCode.Should().Be(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());
            (await sent.Content.ReadFromJsonAsync<API.Models.Common.ApiResponse<int>>())!.Data.Should().Be(1);
            (await teacher.PostAsJsonAsync(url, new { Title = "New lesson", Message = "again" })).StatusCode.Should().Be(HttpStatusCode.Conflict);

            var told = await ExecuteDbContextAsync(async db =>
            {
                var users = await db.Set<User>().Where(u => u.Email == "student@example.com" || u.Email == "second@example.com").ToDictionaryAsync(u => u.Email, u => u.UserID);
                var titles = await db.Set<Notification>().Where(n => n.Title.Contains("New lesson")).Select(n => n.UserID).ToListAsync();
                return (Told: titles.Contains(users["student@example.com"]), NotTold: !titles.Contains(users["second@example.com"]));
            });
            told.Told.Should().BeTrue();
            told.NotTold.Should().BeTrue();
        }
    }
}
