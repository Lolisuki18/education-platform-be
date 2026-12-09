using Asp.Versioning;
using Application.Results;
using API.Models.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Mediation;
using Application.Features.Enrollments.Queries.GetEnrollmentDetail;
using Application.Features.Enrollments.Commands;
using Application.Features.Enrollments.Queries;

namespace API.Controllers
{
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api/enrollments")]
    [Route("api/v{version:apiVersion}/enrollments")]
    [Authorize(Roles = "Student")]
    public class EnrollmentsController : ControllerBase
    {
        private readonly IMediator mediator;

        public EnrollmentsController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        [HttpGet]
        public async Task<ActionResult<ApiResponse<PagedResult<EnrollmentDTO>>>> ListEnrollments([FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 10)
        {
            if (pageSize > 100) pageSize = 100;
            if (pageSize <= 0) pageSize = 10;
            if (pageIndex <= 0) pageIndex = 1;

            var result = await mediator.Send(new GetStudentEnrollmentsQuery { PageIndex = pageIndex, PageSize = pageSize }, HttpContext.RequestAborted);
            return Ok(ApiResponse<PagedResult<EnrollmentDTO>>.Success(result));
        }

        [HttpGet("{EnrollmentID:guid}")]
        public async Task<ActionResult<ApiResponse<EnrollmentDetailDTO>>> GetEnrollment([FromRoute] GetEnrollmentDetailQuery query)
        {
            var result = await mediator.Send(query, HttpContext.RequestAborted);
            return Ok(ApiResponse<EnrollmentDetailDTO>.Success(result));
        }

        /// <summary>What moving to the version on sale would do to the student's progress (nothing is changed).</summary>
        [HttpGet("{enrollmentId:guid}/upgrade")]
        public async Task<ActionResult<ApiResponse<Domain.EnrollmentManagement.ValueObject.UpgradePreview>>> UpgradePreview(Guid enrollmentId)
        {
            var result = await mediator.Send(new Application.Features.Enrollments.Queries.GetUpgradePreviewQuery { EnrollmentID = enrollmentId }, HttpContext.RequestAborted);
            return Ok(ApiResponse<Domain.EnrollmentManagement.ValueObject.UpgradePreview>.Success(result));
        }

        /// <summary>Moves the student to the version of the course on sale now; progress on what did not change is kept.</summary>
        [HttpPost("{enrollmentId:guid}/upgrade")]
        public async Task<ActionResult<ApiResponse>> Upgrade(Guid enrollmentId)
        {
            await mediator.Send(new UpgradeEnrollmentCommand { EnrollmentID = enrollmentId }, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("You are now on the latest version of the course."));
        }

        [HttpPost("progress/lesson")]
        public async Task<ActionResult<ApiResponse>> UpdateLessonProgress([FromBody] UpdateLessonProgressCommand command)
        {
            await mediator.Send(command);
            return Ok(ApiResponse.Success("Lesson progress updated successfully."));
        }

        [HttpPost("progress/quiz")]
        public async Task<ActionResult<ApiResponse<SubmitQuizResult>>> UpdateQuizProgress([FromBody] SubmitQuizCommand command)
        {
            var result = await mediator.Send(command);
            return Ok(ApiResponse<SubmitQuizResult>.Success(result));
        }
    }
}
