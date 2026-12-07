using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using API.Models.Common;
using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.EnrollmentManagement.Aggregate;
using Domain.EnrollmentManagement.Entity;
using Domain.EnrollmentManagement.Enum;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>Progress is measured against the whole course, only the course's own ids are accepted, and answers stay secret.</summary>
    public class ProgressIntegrityTests : IntegrationTestBase
    {
        private sealed record Ids(Guid EnrollmentId, Guid ChapterId, Guid LessonId, Guid QuizA, Guid QuizB);

        public ProgressIntegrityTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<Guid> CreateCourseAsync()
        {
            await LoginExistingUserAsync("teacher@example.com", "Password123!");

            var (gradeId, subjectId) = await ExecuteDbContextAsync(async db =>
                ((await db.Set<Grade>().FirstAsync()).GradeID, (await db.Set<Subject>().FirstAsync()).SubjectID));

            var fields = new Dictionary<string, string>
            {
                { "Title", "Progress" },
                { "Description", "Progress integrity" },
                { "Price", "15000" },
                { "ThumbnailName", "p.jpg" },
                { "Slug", "progress-" + Guid.NewGuid().ToString("N")[..8] },
                { "Prerequisites", "none" },
                { "LearningOutcomes", "Finish" },
                { "GradeID", gradeId.ToString() },
                { "SubjectID", subjectId.ToString() },
                { "Chapters[0].Title", "Chapter 1" },
                { "Chapters[0].Description", "Basics" },
                { "Chapters[0].Order", "1" },
                { "Chapters[0].Lessons[0].Title", "Lesson 1" },
                { "Chapters[0].Lessons[0].Objectives", "Know" },
                { "Chapters[0].Lessons[0].Description", "Intro" },
                { "Chapters[0].Lessons[0].VideoUrl", "https://example.com/p" },
                { "Chapters[0].Lessons[0].Order", "1" },
                { "Chapters[0].Lessons[0].Quizzes[0].Question", "Quiz A" },
                { "Chapters[0].Lessons[0].Quizzes[0].Answer.Type", "1" },
                { "Chapters[0].Lessons[0].Quizzes[0].Answer.CorrectAnswers[0]", "yes" },
                { "Chapters[0].Lessons[0].Quizzes[0].Answer.Options[0]", "yes" },
                { "Chapters[0].Lessons[0].Quizzes[0].Answer.Options[1]", "no" },
                { "Chapters[0].Lessons[0].Quizzes[1].Question", "Quiz B" },
                { "Chapters[0].Lessons[0].Quizzes[1].Answer.Type", "1" },
                { "Chapters[0].Lessons[0].Quizzes[1].Answer.CorrectAnswers[0]", "yes" },
                { "Chapters[0].Lessons[0].Quizzes[1].Answer.Options[0]", "yes" },
                { "Chapters[0].Lessons[0].Quizzes[1].Answer.Options[1]", "no" },
                // A second lesson, so finishing the first one is not finishing the course
                { "Chapters[0].Lessons[1].Title", "Lesson 2" },
                { "Chapters[0].Lessons[1].Objectives", "Know more" },
                { "Chapters[0].Lessons[1].Description", "More" },
                { "Chapters[0].Lessons[1].VideoUrl", "https://example.com/p2" },
                { "Chapters[0].Lessons[1].Order", "2" }
            };

            var content = CreateMultipartFormContent(fields, new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0 }, "ThumbnailFile", "p.jpg", "image/jpeg");
            var response = await Client.PostAsync("/api/courses", content);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ApiResponse<Guid>>())!.Data;
        }

        private async Task<Ids> EnrollStudentAsync(Guid courseId)
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var student = await db.Set<User>().FirstAsync(u => u.Email == "student@example.com");
                var enrollment = new Enrollment(Guid.NewGuid(), student.UserID, courseId, null);
                db.Set<Enrollment>().Add(enrollment);
                db.Set<CourseProgress>().Add(new CourseProgress(Guid.NewGuid(), enrollment.EnrollmentID));

                var quizzes = await db.Set<Quiz>().Where(q => q.Question == "Quiz A" || q.Question == "Quiz B").ToListAsync();
                var a = quizzes.Where(q => q.Question == "Quiz A").Select(q => q).First(q => db.Set<Lesson>().Any(l => l.LessonID == q.LessonID && db.Set<Chapter>().Any(c => c.ChapterID == l.ChapterID && c.CourseID == courseId)));
                var b = quizzes.First(q => q.Question == "Quiz B" && q.LessonID == a.LessonID);
                var lesson = await db.Set<Lesson>().FirstAsync(l => l.LessonID == a.LessonID);
                await db.SaveChangesAsync();
                return new Ids(enrollment.EnrollmentID, lesson.ChapterID, lesson.LessonID, a.QuizID, b.QuizID);
            });
        }

        private static Task<HttpResponseMessage> SubmitAsync(HttpClient client, Ids ids, Guid quizId, string answer, Guid? lessonId = null) =>
            client.PostAsJsonAsync("/api/enrollments/progress/quiz", new
            {
                EnrollmentID = ids.EnrollmentId,
                ChapterID = ids.ChapterId,
                LessonID = lessonId ?? ids.LessonId,
                QuizID = quizId,
                SelectedAnswers = new List<string> { answer }
            });

        [Fact]
        public async Task FinishingOneLessonOfTheCourse_DoesNotFinishTheCourse()
        {
            var ids = await EnrollStudentAsync(await CreateCourseAsync());
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            (await SubmitAsync(student, ids, ids.QuizA, "yes")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await SubmitAsync(student, ids, ids.QuizB, "yes")).StatusCode.Should().Be(HttpStatusCode.OK);

            var enrollment = await ExecuteDbContextAsync(db => db.Set<Enrollment>().FirstAsync(e => e.EnrollmentID == ids.EnrollmentId));
            enrollment.Status.Should().Be(EnrollmentStatus.Active);
        }

        [Fact]
        public async Task AQuizFromAnotherLesson_IsRejected()
        {
            var ids = await EnrollStudentAsync(await CreateCourseAsync());
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            var response = await SubmitAsync(student, ids, Guid.NewGuid(), "yes");

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task ALessonOfAnotherCourse_IsRejected()
        {
            var ids = await EnrollStudentAsync(await CreateCourseAsync());
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            var response = await student.PostAsJsonAsync("/api/enrollments/progress/lesson", new
            {
                EnrollmentID = ids.EnrollmentId,
                ChapterID = ids.ChapterId,
                LessonID = Guid.NewGuid(),
                IsCompleted = true
            });

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task ParallelSubmissions_NeverDuplicateTheProgressRows_OrFail()
        {
            var ids = await EnrollStudentAsync(await CreateCourseAsync());
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");

            var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
                SubmitAsync(student, ids, i % 2 == 0 ? ids.QuizA : ids.QuizB, "yes")));

            responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
            var (chapters, lessons, quizzes) = await ExecuteDbContextAsync(async db => (
                await db.Set<ChapterProgress>().CountAsync(c => db.Set<CourseProgress>().Any(p => p.CourseProgressID == c.CourseProgressID && p.EnrollmentID == ids.EnrollmentId)),
                await db.Set<LessonProgress>().CountAsync(l => l.LessonID == ids.LessonId),
                await db.Set<QuizProgress>().CountAsync(q => q.QuizID == ids.QuizA || q.QuizID == ids.QuizB)));
            chapters.Should().Be(1);
            lessons.Should().Be(1);
            quizzes.Should().Be(2);
        }

        [Fact]
        public async Task TheEnrollmentDetail_DoesNotRevealTheCorrectAnswers()
        {
            var ids = await EnrollStudentAsync(await CreateCourseAsync());
            var student = await CreateAuthenticatedClientAsync("student@example.com", "Password123!");
            (await SubmitAsync(student, ids, ids.QuizA, "no")).StatusCode.Should().Be(HttpStatusCode.OK);

            var response = await student.GetAsync($"/api/enrollments/{ids.EnrollmentId}");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var revealed = new List<string>();
            Collect(json.RootElement, revealed);
            revealed.Should().BeEmpty("the correct answers are what the student is being tested on");
        }

        private static void Collect(JsonElement element, List<string> revealed)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var property in element.EnumerateObject())
                    {
                        if (string.Equals(property.Name, "correctAnswers", StringComparison.OrdinalIgnoreCase)
                            && property.Value.ValueKind == JsonValueKind.Array && property.Value.GetArrayLength() > 0)
                        {
                            revealed.Add(property.Value.ToString());
                        }
                        Collect(property.Value, revealed);
                    }
                    break;
                case JsonValueKind.Array:
                    foreach (var item in element.EnumerateArray()) Collect(item, revealed);
                    break;
            }
        }
    }
}
