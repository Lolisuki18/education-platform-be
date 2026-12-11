using Asp.Versioning;
using Application.Results;
using Application.Features.StudentReview.Command;
using Application.Features.StudentReview.Queries;
using API.Models.Common;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api/courses/{courseId:guid}/reviews")]
    [Route("api/v{version:apiVersion}/courses/{courseId:guid}/reviews")]
    public class ReviewsController : ControllerBase
    {
        private readonly IMediator mediator;

        public ReviewsController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        [Authorize(Roles = "Student")]
        [HttpPost]
        public async Task<ActionResult<ApiResponse<CourseReviewDTO>>> CreateReview(Guid courseId, [FromBody] CreateReviewCommand command)
        {
            command.CourseId = courseId;
            var result = await mediator.Send(command);
            return Ok(ApiResponse<CourseReviewDTO>.Success(result, "Review submitted successfully."));
        }

        /// <summary>The teacher of the course answers a review in public (answering again replaces the earlier answer).</summary>
        [Authorize(Roles = "Teacher")]
        [HttpPut("{reviewId:guid}/reply")]
        public async Task<ActionResult<ApiResponse>> ReplyToReview(Guid courseId, Guid reviewId, [FromBody] DiscussionsController.TextRequest request)
        {
            await mediator.Send(new ReplyToReviewCommand { CourseId = courseId, ReviewId = reviewId, Reply = request.Body }, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("Reply saved."));
        }

        [Authorize(Roles = "Teacher")]
        [HttpDelete("{reviewId:guid}/reply")]
        public async Task<ActionResult<ApiResponse>> RemoveReply(Guid courseId, Guid reviewId)
        {
            await mediator.Send(new RemoveReviewReplyCommand { CourseId = courseId, ReviewId = reviewId }, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("Reply removed."));
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<ApiResponse<PagedResult<CourseReviewDTO>>>> GetCourseReviews(Guid courseId, [FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 10)
        {
            var result = await mediator.Send(new GetCourseReviewsQuery
            {
                CourseId = courseId,
                PageIndex = pageIndex,
                PageSize = pageSize
            }, HttpContext.RequestAborted);
            return Ok(ApiResponse<PagedResult<CourseReviewDTO>>.Success(result));
        }

        /// <summary>
        /// The same reviews, newest first, read with a cursor instead of a page number: send the previous answer's
        /// <c>nextCursor</c> to continue. Rows added or removed meanwhile can never make a page skip or repeat a review.
        /// </summary>
        [AllowAnonymous]
        [HttpGet("feed")]
        public async Task<ActionResult<ApiResponse<Application.Common.CursorPage<CourseReviewDTO>>>> GetCourseReviewsFeed(
            Guid courseId, [FromQuery] string? cursor = null, [FromQuery] int limit = 10)
        {
            var result = await mediator.Send(new GetCourseReviewsFeedQuery
            {
                CourseId = courseId,
                Cursor = cursor,
                Limit = limit
            }, HttpContext.RequestAborted);
            return Ok(ApiResponse<Application.Common.CursorPage<CourseReviewDTO>>.Success(result));
        }
    }
}
