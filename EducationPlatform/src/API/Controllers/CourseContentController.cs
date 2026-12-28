using API.Models.Common;
using Application.Features.Courses.Editing;
using Asp.Versioning;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// What the teacher of a course changes in the version being worked on: a draft of a published course, or a course that
    /// was sent back. A version that is on sale, or waiting for a review, cannot be changed.
    /// </summary>
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Authorize(Roles = "Teacher")]
    [Route("api/courses/{courseId:guid}")]
    [Route("api/v{version:apiVersion}/courses/{courseId:guid}")]
    public class CourseContentController : ControllerBase
    {
        private readonly IMediator mediator;

        public CourseContentController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        /// <summary>The revision the caller was looking at, from <c>If-Match</c> (optional; a plain number, quoted or not).</summary>
        private void ReadExpectedRevision(ICourseEdit command)
        {
            var header = Request.Headers.IfMatch.ToString().Trim().Trim('"');
            if (string.IsNullOrEmpty(header))
                return;

            if (!int.TryParse(header, out var revision))
                throw new Application.Exceptions.BadRequestException("If-Match must be the revision number of the course version.");

            command.ExpectedRevision = revision;
        }

        private async Task<ActionResult<ApiResponse<string>>> Done<T>(T command, string message) where T : IRequest<Unit>, ICourseEdit
        {
            ReadExpectedRevision(command);
            await mediator.Send(command, HttpContext.RequestAborted);
            Response.Headers.ETag = $"\"{command.Revision}\"";
            return Ok(ApiResponse<string>.Success(message));
        }

        private async Task<ActionResult<ApiResponse<Guid>>> Created<T>(T command, string message) where T : IRequest<Guid>, ICourseEdit
        {
            ReadExpectedRevision(command);
            var id = await mediator.Send(command, HttpContext.RequestAborted);
            Response.Headers.ETag = $"\"{command.Revision}\"";
            return Ok(ApiResponse<Guid>.Success(id, message));
        }

        // ----- The course itself
        /// <summary>Title, description and the other details. While the course is on sale the change waits in the draft (pendingDetails) until an admin approves it.</summary>
        [HttpPut]
        public Task<ActionResult<ApiResponse<string>>> UpdateDetails(Guid courseId, [FromBody] UpdateCourseDetailsCommand command)
        {
            command.CourseID = courseId;
            return Done(command, "Course details updated.");
        }

        /// <summary>A new picture for the course (multipart, field <c>file</c>). While the course is on sale the picture waits in the draft until an admin approves it.</summary>
        [HttpPut("thumbnail")]
        public Task<ActionResult<ApiResponse<string>>> ChangeThumbnail(Guid courseId, IFormFile file) =>
            Done(new ChangeCourseThumbnailCommand
            {
                CourseID = courseId,
                FileStream = file?.OpenReadStream(),
                FileExtension = file != null ? Path.GetExtension(file.FileName) : null
            }, "Thumbnail updated.");

        /// <summary>The price applies to new orders; it can change at any time.</summary>
        [HttpPut("price")]
        public Task<ActionResult<ApiResponse<string>>> ChangePrice(Guid courseId, [FromBody] ChangeCoursePriceCommand command)
        {
            command.CourseID = courseId;
            return Done(command, "Price updated.");
        }

        /// <summary>Gives up the new version being worked on; the version on sale stays as it is.</summary>
        [HttpDelete("draft")]
        public Task<ActionResult<ApiResponse<string>>> DiscardDraft(Guid courseId) =>
            Done(new DiscardDraftCommand { CourseID = courseId }, "Draft discarded.");

        // ----- Chapters
        [HttpPost("chapters")]
        public Task<ActionResult<ApiResponse<Guid>>> AddChapter(Guid courseId, [FromBody] AddChapterCommand command)
        {
            command.CourseID = courseId;
            return Created(command, "Chapter added.");
        }

        [HttpPut("chapters/{chapterId:guid}")]
        public Task<ActionResult<ApiResponse<string>>> UpdateChapter(Guid courseId, Guid chapterId, [FromBody] UpdateChapterCommand command)
        {
            command.CourseID = courseId;
            command.ChapterID = chapterId;
            return Done(command, "Chapter updated.");
        }

        [HttpDelete("chapters/{chapterId:guid}")]
        public Task<ActionResult<ApiResponse<string>>> RemoveChapter(Guid courseId, Guid chapterId) =>
            Done(new RemoveChapterCommand { CourseID = courseId, ChapterID = chapterId }, "Chapter removed.");

        [HttpPut("chapters/order")]
        public Task<ActionResult<ApiResponse<string>>> ReorderChapters(Guid courseId, [FromBody] ReorderChaptersCommand command)
        {
            command.CourseID = courseId;
            return Done(command, "Chapters reordered.");
        }

        // ----- Lessons
        [HttpPost("chapters/{chapterId:guid}/lessons")]
        public Task<ActionResult<ApiResponse<Guid>>> AddLesson(Guid courseId, Guid chapterId, [FromBody] AddLessonCommand command)
        {
            command.CourseID = courseId;
            command.ChapterID = chapterId;
            return Created(command, "Lesson added.");
        }

        [HttpPut("chapters/{chapterId:guid}/lessons/order")]
        public Task<ActionResult<ApiResponse<string>>> ReorderLessons(Guid courseId, Guid chapterId, [FromBody] ReorderLessonsCommand command)
        {
            command.CourseID = courseId;
            command.ChapterID = chapterId;
            return Done(command, "Lessons reordered.");
        }

        [HttpPut("lessons/{lessonId:guid}")]
        public Task<ActionResult<ApiResponse<string>>> UpdateLesson(Guid courseId, Guid lessonId, [FromBody] UpdateLessonCommand command)
        {
            command.CourseID = courseId;
            command.LessonID = lessonId;
            return Done(command, "Lesson updated.");
        }

        [HttpDelete("lessons/{lessonId:guid}")]
        public Task<ActionResult<ApiResponse<string>>> RemoveLesson(Guid courseId, Guid lessonId) =>
            Done(new RemoveLessonCommand { CourseID = courseId, LessonID = lessonId }, "Lesson removed.");

        // ----- Quizzes
        [HttpPost("lessons/{lessonId:guid}/quizzes")]
        public Task<ActionResult<ApiResponse<Guid>>> AddQuiz(Guid courseId, Guid lessonId, [FromBody] AddQuizCommand command)
        {
            command.CourseID = courseId;
            command.LessonID = lessonId;
            return Created(command, "Quiz added.");
        }

        /// <summary>
        /// Adds many quizzes to a lesson from a CSV file (multipart, field <c>file</c>). Columns: question, type
        /// (single, multiple, truefalse), options, answers, note; options and answers separated by |. Any bad row refuses the
        /// whole file. Importing the same file twice adds the questions twice.
        /// </summary>
        [HttpPost("lessons/{lessonId:guid}/quizzes/import")]
        [RequestSizeLimit(QuizCsv.MaxBytes + 4096)]
        public async Task<ActionResult<ApiResponse<int>>> ImportQuizzes(Guid courseId, Guid lessonId, IFormFile file)
        {
            if (file == null || file.Length > QuizCsv.MaxBytes)
                throw new Application.Exceptions.BadRequestException($"Send a CSV file of at most {QuizCsv.MaxBytes / 1024} KB.");

            using var content = new MemoryStream();
            await file.CopyToAsync(content, HttpContext.RequestAborted);
            var command = new ImportQuizzesCommand { CourseID = courseId, LessonID = lessonId, File = content.ToArray() };
            ReadExpectedRevision(command);
            var added = await mediator.Send(command, HttpContext.RequestAborted);
            Response.Headers.ETag = $"\"{command.Revision}\"";
            return Ok(ApiResponse<int>.Success(added, "Quizzes imported."));
        }

        [HttpPut("quizzes/{quizId:guid}")]
        public Task<ActionResult<ApiResponse<string>>> UpdateQuiz(Guid courseId, Guid quizId, [FromBody] UpdateQuizCommand command)
        {
            command.CourseID = courseId;
            command.QuizID = quizId;
            return Done(command, "Quiz updated.");
        }

        [HttpDelete("quizzes/{quizId:guid}")]
        public Task<ActionResult<ApiResponse<string>>> RemoveQuiz(Guid courseId, Guid quizId) =>
            Done(new RemoveQuizCommand { CourseID = courseId, QuizID = quizId }, "Quiz removed.");

        // ----- Materials
        [HttpPost("lessons/{lessonId:guid}/materials")]
        public Task<ActionResult<ApiResponse<Guid>>> AddMaterial(Guid courseId, Guid lessonId, [FromBody] AddMaterialCommand command)
        {
            command.CourseID = courseId;
            command.LessonID = lessonId;
            return Created(command, "Material added.");
        }

        [HttpPut("materials/{materialId:guid}")]
        public Task<ActionResult<ApiResponse<string>>> UpdateMaterial(Guid courseId, Guid materialId, [FromBody] UpdateMaterialCommand command)
        {
            command.CourseID = courseId;
            command.MaterialID = materialId;
            return Done(command, "Material updated.");
        }

        [HttpDelete("materials/{materialId:guid}")]
        public Task<ActionResult<ApiResponse<string>>> RemoveMaterial(Guid courseId, Guid materialId) =>
            Done(new RemoveMaterialCommand { CourseID = courseId, MaterialID = materialId }, "Material removed.");

        // ----- Assignments
        [HttpPost("lessons/{lessonId:guid}/assignments")]
        public Task<ActionResult<ApiResponse<Guid>>> AddAssignment(Guid courseId, Guid lessonId, [FromBody] AddAssignmentCommand command)
        {
            command.CourseID = courseId;
            command.LessonID = lessonId;
            return Created(command, "Assignment added.");
        }

        [HttpPut("assignments/{assignmentId:guid}")]
        public Task<ActionResult<ApiResponse<string>>> UpdateAssignment(Guid courseId, Guid assignmentId, [FromBody] UpdateAssignmentCommand command)
        {
            command.CourseID = courseId;
            command.AssignmentID = assignmentId;
            return Done(command, "Assignment updated.");
        }

        [HttpDelete("assignments/{assignmentId:guid}")]
        public Task<ActionResult<ApiResponse<string>>> RemoveAssignment(Guid courseId, Guid assignmentId) =>
            Done(new RemoveAssignmentCommand { CourseID = courseId, AssignmentID = assignmentId }, "Assignment removed.");
    }
}
