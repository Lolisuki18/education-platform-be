using API.Models.Common;
using Application.Features.Announcements;
using Asp.Versioning;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>A teacher's message to everybody who is learning a course.</summary>
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api")]
    [Route("api/v{version:apiVersion}")]
    [Authorize(Roles = "Teacher")]
    public class AnnouncementsController : ControllerBase
    {
        private readonly IMediator mediator;

        public AnnouncementsController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        public class AnnouncementRequest
        {
            public string Title { get; set; } = string.Empty;
            public string Message { get; set; } = string.Empty;
        }

        /// <summary>Notifies every student of the course (in the app, and by e-mail when notification e-mails are on). Returns how many were told.</summary>
        [HttpPost("courses/{courseId:guid}/announcements")]
        public async Task<ActionResult<ApiResponse<int>>> Announce(Guid courseId, [FromBody] AnnouncementRequest request)
        {
            var told = await mediator.Send(
                new AnnounceToCourseCommand { CourseID = courseId, Title = request.Title, Message = request.Message }, HttpContext.RequestAborted);
            return Ok(ApiResponse<int>.Success(told, $"{told} student(s) were told."));
        }
    }
}
