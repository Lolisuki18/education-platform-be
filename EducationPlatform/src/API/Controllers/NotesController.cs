using API.Models.Common;
using Application.Features.Notes;
using Asp.Versioning;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>The private notes a student keeps on lessons.</summary>
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api")]
    [Route("api/v{version:apiVersion}")]
    [Authorize(Roles = "Student")]
    public class NotesController : ControllerBase
    {
        private readonly IMediator mediator;

        public NotesController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        [HttpGet("courses/{courseId:guid}/lessons/{lessonId:guid}/notes")]
        public async Task<ActionResult<ApiResponse<List<LessonNoteDTO>>>> List(Guid courseId, Guid lessonId)
        {
            var result = await mediator.Send(new GetLessonNotesQuery { CourseID = courseId, LessonID = lessonId }, HttpContext.RequestAborted);
            return Ok(ApiResponse<List<LessonNoteDTO>>.Success(result));
        }

        [HttpPost("courses/{courseId:guid}/lessons/{lessonId:guid}/notes")]
        public async Task<ActionResult<ApiResponse<Guid>>> Add(Guid courseId, Guid lessonId, [FromBody] AddLessonNoteCommand command)
        {
            command.CourseID = courseId;
            command.LessonID = lessonId;
            var id = await mediator.Send(command, HttpContext.RequestAborted);
            return StatusCode(201, ApiResponse<Guid>.Success(id, "Note saved.", 201));
        }

        [HttpPut("notes/{noteId:guid}")]
        public async Task<ActionResult<ApiResponse>> Edit(Guid noteId, [FromBody] EditLessonNoteCommand command)
        {
            command.NoteID = noteId;
            await mediator.Send(command, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("Note updated."));
        }

        [HttpDelete("notes/{noteId:guid}")]
        public async Task<ActionResult<ApiResponse>> Delete(Guid noteId)
        {
            await mediator.Send(new DeleteLessonNoteCommand { NoteID = noteId }, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("Note deleted."));
        }
    }
}
