using API.Models.Common;
using Application.Features.Assignments;
using Application.Results;
using Asp.Versioning;
using Domain.EnrollmentManagement.Aggregate;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Assignments: students send answers, the teacher of the course marks them.</summary>
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api")]
    [Route("api/v{version:apiVersion}")]
    public class SubmissionsController : ControllerBase
    {
        private readonly IMediator mediator;

        public SubmissionsController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        public class SubmitAssignmentRequest
        {
            public string Content { get; set; } = string.Empty;
        }

        public class GradeSubmissionRequest
        {
            public int Score { get; set; }
            public string? Feedback { get; set; }
        }

        /// <summary>The student sends (or replaces, until it is graded) the answer to an assignment of the course version they are learning.</summary>
        [Authorize(Roles = "Student")]
        [HttpPut("enrollments/{enrollmentId:guid}/assignments/{assignmentId:guid}/submission")]
        public async Task<ActionResult<ApiResponse<SubmissionDTO>>> Submit(Guid enrollmentId, Guid assignmentId, [FromBody] SubmitAssignmentRequest request)
        {
            var result = await mediator.Send(
                new SubmitAssignmentCommand { EnrollmentID = enrollmentId, AssignmentID = assignmentId, Content = request.Content }, HttpContext.RequestAborted);
            return Ok(ApiResponse<SubmissionDTO>.Success(result));
        }

        /// <summary>The student's own answer, its score and the teacher's feedback.</summary>
        [Authorize(Roles = "Student")]
        [HttpGet("enrollments/{enrollmentId:guid}/assignments/{assignmentId:guid}/submission")]
        public async Task<ActionResult<ApiResponse<SubmissionDTO>>> GetMine(Guid enrollmentId, Guid assignmentId)
        {
            var result = await mediator.Send(new GetMySubmissionQuery { EnrollmentID = enrollmentId, AssignmentID = assignmentId }, HttpContext.RequestAborted);
            return Ok(ApiResponse<SubmissionDTO>.Success(result));
        }

        /// <summary>What the students of a course have sent, the ones waiting for a mark first.</summary>
        [Authorize(Roles = "Teacher")]
        [HttpGet("courses/{courseId:guid}/submissions")]
        public async Task<ActionResult<ApiResponse<PagedResult<TeacherSubmissionDTO>>>> List(
            Guid courseId, [FromQuery] bool ungradedOnly = false, [FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 20)
        {
            var result = await mediator.Send(
                new GetCourseSubmissionsQuery { CourseID = courseId, UngradedOnly = ungradedOnly, PageIndex = pageIndex, PageSize = pageSize }, HttpContext.RequestAborted);
            return Ok(ApiResponse<PagedResult<TeacherSubmissionDTO>>.Success(result));
        }

        /// <summary>
        /// Attaches one file (multipart, field <c>file</c>: PDF, PNG or JPEG, at most 5 MB) to an answer already sent, replacing
        /// the earlier file. Not after grading.
        /// </summary>
        [Authorize(Roles = "Student")]
        [HttpPut("enrollments/{enrollmentId:guid}/assignments/{assignmentId:guid}/submission/attachment")]
        [RequestSizeLimit(AssignmentSubmission.MaxAttachmentBytes + 4096)]
        public async Task<ActionResult<ApiResponse<SubmissionDTO>>> Attach(Guid enrollmentId, Guid assignmentId, IFormFile file)
        {
            if (file == null || file.Length > AssignmentSubmission.MaxAttachmentBytes)
                throw new Application.Exceptions.BadRequestException($"Send a file of at most {AssignmentSubmission.MaxAttachmentBytes / 1024 / 1024} MB.");

            using var content = new MemoryStream();
            await file.CopyToAsync(content, HttpContext.RequestAborted);
            var result = await mediator.Send(new AttachSubmissionFileCommand
            {
                EnrollmentID = enrollmentId,
                AssignmentID = assignmentId,
                FileName = file.FileName,
                Data = content.ToArray()
            }, HttpContext.RequestAborted);
            return Ok(ApiResponse<SubmissionDTO>.Success(result));
        }

        /// <summary>The attached file, for the student who sent it and the teacher of the course.</summary>
        [Authorize]
        [HttpGet("submissions/{submissionId:guid}/attachment")]
        public async Task<IActionResult> Download(Guid submissionId)
        {
            var file = await mediator.Send(new GetSubmissionFileQuery { SubmissionID = submissionId }, HttpContext.RequestAborted);
            Response.Headers.CacheControl = "private, no-store";
            return File(file.Data, file.ContentType, file.Name);
        }

        /// <summary>The marks of the whole class as a CSV file. Use <c>separator=;</c> if Excel shows everything in one column.</summary>
        [Authorize(Roles = "Teacher")]
        [HttpGet("courses/{courseId:guid}/grades/export")]
        public async Task<IActionResult> ExportGrades(Guid courseId, [FromQuery] string separator = ",")
        {
            var csv = await mediator.Send(new ExportGradesQuery { CourseID = courseId, Separator = separator == ";" ? ';' : ',' }, HttpContext.RequestAborted);
            Response.Headers.CacheControl = "private, no-store";
            return File(csv, "text/csv; charset=utf-8", $"grades-{courseId}.csv");
        }

        /// <summary>The teacher marks a submission (0 to the assignment's maximum) and may leave feedback; the student is notified.</summary>
        [Authorize(Roles = "Teacher")]
        [HttpPost("submissions/{submissionId:guid}/grade")]
        public async Task<ActionResult<ApiResponse<SubmissionDTO>>> Grade(Guid submissionId, [FromBody] GradeSubmissionRequest request)
        {
            var result = await mediator.Send(
                new GradeSubmissionCommand { SubmissionID = submissionId, Score = request.Score, Feedback = request.Feedback }, HttpContext.RequestAborted);
            return Ok(ApiResponse<SubmissionDTO>.Success(result));
        }
    }
}
