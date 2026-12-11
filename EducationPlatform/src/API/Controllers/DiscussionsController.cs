using API.Models.Common;
using Application.Features.Discussions;
using Application.Results;
using Asp.Versioning;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Questions and answers under a lesson, shared by every version of the course.</summary>
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api")]
    [Route("api/v{version:apiVersion}")]
    public class DiscussionsController : ControllerBase
    {
        private readonly IMediator mediator;

        public DiscussionsController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        public class TextRequest
        {
            public string Body { get; set; } = string.Empty;
        }

        /// <summary>A student of the course asks a question under a lesson of the version they are learning.</summary>
        [Authorize(Roles = "Student")]
        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(API.Extensions.RateLimitPolicies.Discussion)]
        [HttpPost("courses/{courseId:guid}/lessons/{lessonId:guid}/questions")]
        public async Task<ActionResult<ApiResponse<Guid>>> Ask(Guid courseId, Guid lessonId, [FromBody] TextRequest request)
        {
            var id = await mediator.Send(new AskQuestionCommand { CourseID = courseId, LessonID = lessonId, Body = request.Body }, HttpContext.RequestAborted);
            return Ok(ApiResponse<Guid>.Success(id));
        }

        /// <summary>The questions under a lesson (newest first) with their replies. For the teacher and the students of the course.</summary>
        [Authorize(Roles = "Student,Teacher")]
        [HttpGet("courses/{courseId:guid}/lessons/{lessonId:guid}/questions")]
        public async Task<ActionResult<ApiResponse<PagedResult<QuestionDTO>>>> List(
            Guid courseId, Guid lessonId, [FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 10)
        {
            var result = await mediator.Send(
                new GetLessonQuestionsQuery { CourseID = courseId, LessonID = lessonId, PageIndex = pageIndex, PageSize = pageSize }, HttpContext.RequestAborted);
            return Ok(ApiResponse<PagedResult<QuestionDTO>>.Success(result));
        }

        /// <summary>The teacher answers; the student who asked may follow up. The other side is notified.</summary>
        [Authorize(Roles = "Student,Teacher")]
        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(API.Extensions.RateLimitPolicies.Discussion)]
        [HttpPost("questions/{questionId:guid}/answers")]
        public async Task<ActionResult<ApiResponse<Guid>>> Reply(Guid questionId, [FromBody] TextRequest request)
        {
            var id = await mediator.Send(new ReplyToQuestionCommand { QuestionID = questionId, Body = request.Body }, HttpContext.RequestAborted);
            return Ok(ApiResponse<Guid>.Success(id));
        }
    }
}
