using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using API.Models.Common;
using Application.Common;
using Application.Results;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.IdentityManagement.Aggregate;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace IntegrationTests.Controllers
{
    /// <summary>Reading a course's reviews with a cursor: every review exactly once, even while new ones arrive.</summary>
    public class ReviewFeedTests : IntegrationTestBase
    {
        public ReviewFeedTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private async Task<Guid> SeedReviewsAsync(int count, bool sameMoment = false)
        {
            return await ExecuteDbContextAsync(async db =>
            {
                var course = await db.Set<Course>().FirstAsync();
                var users = new List<User>();
                for (var i = 0; i < count; i++)
                {
                    var user = new User(Guid.NewGuid(), $"reviewer{i}@example.com", "Secret123", $"09000000{i:00}", $"Reviewer {i}", null,
                        Domain.IdentityManagement.Enum.Role.Student, DateTime.UtcNow, true);
                    users.Add(user);
                    db.Set<User>().Add(user);
                }
                await db.SaveChangesAsync();

                var moment = DateTime.UtcNow.AddHours(-1);
                foreach (var (user, i) in users.Select((u, i) => (u, i)))
                {
                    var review = new CourseReview(course.CourseID, user.UserID, 4, $"review {i}");
                    // Equal timestamps are the case a time-only cursor gets wrong: the id has to break the tie
                    typeof(CourseReview).GetProperty(nameof(CourseReview.CreatedAt))!
                        .SetValue(review, sameMoment ? moment : moment.AddMinutes(i));
                    db.Set<CourseReview>().Add(review);
                }
                await db.SaveChangesAsync();
                return course.CourseID;
            });
        }

        private async Task<CursorPage<CourseReviewDTO>> GetFeedAsync(Guid courseId, string? cursor, int limit)
        {
            var url = $"/api/v1/courses/{courseId}/reviews/feed?limit={limit}" + (cursor != null ? $"&cursor={cursor}" : "");
            var response = await Client.GetAsync(url);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ApiResponse<CursorPage<CourseReviewDTO>>>())!.Data!;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task WalkingTheFeed_ReturnsEveryReviewOnce_NewestFirst(bool sameMoment)
        {
            var courseId = await SeedReviewsAsync(7, sameMoment);

            var seen = new List<CourseReviewDTO>();
            string? cursor = null;
            var pages = 0;
            do
            {
                var page = await GetFeedAsync(courseId, cursor, 3);
                seen.AddRange(page.Items);
                cursor = page.NextCursor;
                pages++;
            } while (cursor != null && pages < 10);

            pages.Should().Be(3);
            seen.Should().HaveCount(7);
            seen.Select(r => r.CourseReviewID).Should().OnlyHaveUniqueItems();
            seen.Select(r => r.CreatedAt).Should().BeInDescendingOrder();
        }

        [Fact]
        public async Task ANewReviewArrivingBetweenPages_DoesNotShiftTheNextPage()
        {
            var courseId = await SeedReviewsAsync(5);
            var first = await GetFeedAsync(courseId, null, 2);

            // A newer review appears after the client read page one: with page numbers this pushes a row onto page two twice
            await ExecuteDbContextAsync(async db =>
            {
                var user = new User(Guid.NewGuid(), "late@example.com", "Secret123", "0977000099", "Late", null,
                    Domain.IdentityManagement.Enum.Role.Student, DateTime.UtcNow, true);
                db.Set<User>().Add(user);
                await db.SaveChangesAsync();
                db.Set<CourseReview>().Add(new CourseReview(courseId, user.UserID, 5, "late"));
                await db.SaveChangesAsync();
            });

            var second = await GetFeedAsync(courseId, first.NextCursor, 2);

            second.Items.Select(r => r.CourseReviewID).Should().NotIntersectWith(first.Items.Select(r => r.CourseReviewID));
            second.Items.Should().HaveCount(2);
            second.Items.Select(r => r.Comment).Should().NotContain("late");
        }

        [Fact]
        public async Task TheLastPage_HasNoCursor()
        {
            var courseId = await SeedReviewsAsync(2);

            var page = await GetFeedAsync(courseId, null, 5);

            page.Items.Should().HaveCount(2);
            page.NextCursor.Should().BeNull();
            page.HasMore.Should().BeFalse();
        }

        [Fact]
        public async Task ABrokenCursor_IsABadRequest_NotAServerError()
        {
            var courseId = await SeedReviewsAsync(1);

            var response = await Client.GetAsync($"/api/v1/courses/{courseId}/reviews/feed?cursor=garbage!!");

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task AnUnknownCourse_IsNotFound()
        {
            var response = await Client.GetAsync($"/api/v1/courses/{Guid.NewGuid()}/reviews/feed");

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task TheNumberedList_StillWorks_AndCarriesTheNamesWithoutLoadingTheEntities()
        {
            var courseId = await SeedReviewsAsync(3);

            var response = await Client.GetAsync($"/api/v1/courses/{courseId}/reviews?pageIndex=1&pageSize=2");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var page = (await response.Content.ReadFromJsonAsync<ApiResponse<PagedResult<CourseReviewDTO>>>())!.Data!;
            page.TotalItems.Should().Be(3);
            page.Items.Should().HaveCount(2);
            page.Items.Should().OnlyContain(r => r.Reviewer.StartsWith("Reviewer") && r.CourseName.Length > 0);
        }
    }
}
