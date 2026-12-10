using API.Models.Common;
using Application.Features.Courses.Wishlist;
using Application.Results;
using Asp.Versioning;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>The courses a student saved for later, and suggestions for what to learn next.</summary>
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api")]
    [Route("api/v{version:apiVersion}")]
    [Authorize(Roles = "Student")]
    public class WishlistController : ControllerBase
    {
        private readonly IMediator mediator;

        public WishlistController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        [HttpGet("wishlist")]
        public async Task<ActionResult<ApiResponse<PagedResult<CourseDTO>>>> List([FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 10)
        {
            var result = await mediator.Send(new GetWishlistQuery { PageIndex = pageIndex, PageSize = pageSize }, HttpContext.RequestAborted);
            return Ok(ApiResponse<PagedResult<CourseDTO>>.Success(result));
        }

        /// <summary>Saves a course that is on sale (saving it again changes nothing).</summary>
        [HttpPut("wishlist/{courseId:guid}")]
        public async Task<ActionResult<ApiResponse>> Save(Guid courseId)
        {
            await mediator.Send(new SetWishlistCommand { CourseID = courseId, Saved = true }, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("Saved."));
        }

        [HttpDelete("wishlist/{courseId:guid}")]
        public async Task<ActionResult<ApiResponse>> Forget(Guid courseId)
        {
            await mediator.Send(new SetWishlistCommand { CourseID = courseId, Saved = false }, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("Removed."));
        }

        /// <summary>Courses of the same subjects and grades as the student's own, most popular first.</summary>
        [HttpGet("courses/recommended")]
        public async Task<ActionResult<ApiResponse<List<CourseDTO>>>> Recommended([FromQuery] int limit = 10)
        {
            var result = await mediator.Send(new GetRecommendedCoursesQuery { Limit = limit }, HttpContext.RequestAborted);
            return Ok(ApiResponse<List<CourseDTO>>.Success(result));
        }
    }
}
