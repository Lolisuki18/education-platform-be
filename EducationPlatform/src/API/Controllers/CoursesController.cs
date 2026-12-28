using Asp.Versioning;
using Application.Results;
using Application.Interface;
using Application.Features.Courses.Queries.GetPolicies;
using Application.Features.Complaints.Queries.GetComplaints;
using Application.Features.Complaints.Queries.GetComplaintDetail;
using Application.Features.Complaints.Commands.CreateComplaint;
using Application.Features.Complaints.Commands.ReviewComplaint;
using Application.Features.Academic.Queries.GetDefaultLessons;
using Application.Features.Courses.Queries.GetLandingPage;
using Application.Features.Courses.Queries.GetCoursesPaged;
using Application.Features.Courses.Queries.GetCourseDetail;
using Application.Features.Courses.CreateCourse;
using API.Models.Courses;
using API.Models.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;
using Application.Options;
using API.Extensions;
using Microsoft.AspNetCore.SignalR;
using API.Hubs;
using Mediation;

namespace API.Controllers
{
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api/courses")]
    [Route("api/v{version:apiVersion}/courses")]
    public class CoursesController : ControllerBase
    {
        private readonly IStorageService storageService;
        private readonly IHubContext<CourseHub> courseHub;
        private readonly IMediator mediator;
        private readonly ICurrentUser currentUser;

        public CoursesController(
            IStorageService storageService,
            IHubContext<CourseHub> courseHub,
            IMediator mediator,
            ICurrentUser currentUser)
        {
            this.storageService = storageService;
            this.courseHub = courseHub;
            this.mediator = mediator;
            this.currentUser = currentUser;
        }

        [OutputCache(PolicyName = OutputCachePolicies.PublicListing)]
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<ApiResponse<PagedResult<CourseDTO>>>> ListCourses([FromQuery] GetLandingPageQuery query, [FromQuery] string? status = null)
        {
            if (User.Identity?.IsAuthenticated == true && (User.IsInRole("Admin") || User.IsInRole("Teacher")))
            {
                var pagedQuery = new GetCoursesPagedQuery
                {
                    Title = query.Title,
                    Status = status,
                    PageIndex = query.PageIndex,
                    PageSize = query.PageSize
                };
                var pagedResult = await mediator.Send(pagedQuery, HttpContext.RequestAborted);
                return Ok(ApiResponse<PagedResult<CourseDTO>>.Success(pagedResult));
            }

            var result = await mediator.Send(query, HttpContext.RequestAborted);
            return Ok(ApiResponse<PagedResult<CourseDTO>>.Success(result));
        }

        [OutputCache(PolicyName = OutputCachePolicies.PublicListing)]
        [AllowAnonymous]
        [HttpGet("{id:guid}")]
        public async Task<ActionResult<ApiResponse<CourseDetailDTO>>> GetCourseDetail(Guid id, [FromQuery] Guid? versionId = null)
        {
            var course = await mediator.Send(new GetCourseDetailQuery { CourseID = id, VersionID = versionId }, HttpContext.RequestAborted);
            return Ok(ApiResponse<CourseDetailDTO>.Success(course));
        }

        [Authorize(Roles = "Teacher")]
        [HttpPost]
        public async Task<ActionResult<ApiResponse<Guid>>> CreateCourse([FromForm] CreateCourseDto request)
        {
            var command = new CreateCourseCommand
            {
                Title = request.Title,
                Description = request.Description,
                Price = request.Price,
                ThumbnailName = request.ThumbnailName,
                ThumbnailFileStream = request.ThumbnailFile?.OpenReadStream(),
                ThumbnailFileExtension = request.ThumbnailFile != null ? Path.GetExtension(request.ThumbnailFile.FileName) : null,
                Slug = request.Slug,
                Prerequisites = request.Prerequisites,
                LearningOutcomes = request.LearningOutcomes,
                GradeID = request.GradeID,
                SubjectID = request.SubjectID,
                Chapters = request.Chapters.Select(c => new CreateChapterCommandDto
                {
                    Title = c.Title,
                    Description = c.Description,
                    Order = c.Order,
                    Lessons = c.Lessons.Select(l => new CreateLessonCommandDto
                    {
                        Title = l.Title,
                        Objectives = l.Objectives,
                        Description = l.Description,
                        VideoUrl = l.VideoUrl,
                        Order = l.Order,
                        Quizzes = l.Quizzes.Select(q => new CreateQuizCommandDto
                        {
                            Question = q.Question,
                            Note = q.Note,
                            Answer = new CreateQuizAnswerCommandDto
                            {
                                Type = q.Answer.Type,
                                CorrectAnswers = q.Answer.CorrectAnswers,
                                Options = q.Answer.Options,
                                TrueOrFalse = q.Answer.TrueOrFalse
                            }
                        }).ToList(),
                        Assignments = l.Assignments.Select(a => new CreateAssignmentCommandDto
                        {
                            Title = a.Title,
                            Description = a.Description,
                            MaxScore = a.MaxScore
                        }).ToList(),
                        Materials = l.Materials.Select(m => new CreateMaterialCommandDto
                        {
                            Name = m.Name,
                            Description = m.Description,
                            Url = m.Url,
                            Type = m.Type
                        }).ToList()
                    }).ToList()
                }).ToList()
            };

            var courseId = await mediator.Send(command);

            return Ok(ApiResponse<Guid>.Success(courseId, "Course created successfully and is pending review."));
        }

        [Authorize(Roles = "Teacher")]
        [EnableRateLimiting(RateLimitPolicies.Upload)]
        [RequestSizeLimit(UploadOptions.RequestSizeLimitBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = UploadOptions.RequestSizeLimitBytes)]
        [HttpPost("upload-chunk")]
        public async Task<ActionResult<ApiResponse>> UploadChunk(
            [FromForm] UploadChunkRequestDto request,
            CancellationToken ct)
        {
            if (request.Chunk == null || request.Chunk.Length == 0)
                return BadRequest(ApiResponse.Error("Empty chunk"));

            await using var stream = request.Chunk.OpenReadStream();
            Application.Helpers.FileValidator.ValidateVideoChunk(stream, request.Chunk.Length, request.Index);
            await storageService.SaveChunkAsync(stream, request.UploadId, request.Index, currentUser.Id!.Value, ct);

            return Ok(ApiResponse.Success("Chunk uploaded successfully."));
        }

        [Authorize(Roles = "Teacher")]
        [HttpPost("complete-upload")]
        public async Task<ActionResult<ApiResponse<object>>> CompleteUpload(
            [FromForm] CompleteUploadRequestDto request,
            CancellationToken ct)
        {
            var path = await storageService.CompleteUploadAsync(request.UploadId, request.Extension, currentUser.Id!.Value, ct);

            return Ok(ApiResponse<object>.Success(new
            {
                url = path,
                transcriptUrl = (string?)null
            }, "Upload completed successfully."));
        }

        [OutputCache(PolicyName = OutputCachePolicies.PublicListing)]
        /// <summary>The lessons anybody may watch before buying, with expiring video links.</summary>
        [AllowAnonymous]
        [HttpGet("{id:guid}/preview")]
        public async Task<ActionResult<ApiResponse<List<Application.Features.Courses.Queries.GetPreviewLessons.PreviewLessonDTO>>>> Preview(Guid id)
        {
            var result = await mediator.Send(new Application.Features.Courses.Queries.GetPreviewLessons.GetPreviewLessonsQuery { CourseID = id }, HttpContext.RequestAborted);
            return Ok(ApiResponse<List<Application.Features.Courses.Queries.GetPreviewLessons.PreviewLessonDTO>>.Success(result));
        }

        [AllowAnonymous]
        [HttpGet("default-lessons")]
        public async Task<ActionResult<ApiResponse<IEnumerable<object>>>> GetDefaultLessons([FromQuery] Guid subjectId, [FromQuery] Guid gradeId)
        {
            var defaultLessons = await mediator.Send(new GetDefaultLessonsQuery { SubjectId = subjectId, GradeId = gradeId }, HttpContext.RequestAborted);
            return Ok(ApiResponse<IEnumerable<object>>.Success(defaultLessons));
        }

        [Authorize(Roles = "Student")]
        [HttpPost("complaints")]
        public async Task<ActionResult<ApiResponse<CreateComplaintResponseDto>>> CreateComplaint([FromForm] CreateComplaintRequestDto request)
        {
            var command = new CreateComplaintCommand
            {
                CourseID = request.CourseId,
                Reason = request.Reason,
                EvidenceFileStream = request.EvidenceImage?.OpenReadStream(),
                EvidenceFileExtension = request.EvidenceImage != null ? Path.GetExtension(request.EvidenceImage.FileName) : null
            };

            await mediator.Send(command);

            return Ok(ApiResponse<CreateComplaintResponseDto>.Success(new CreateComplaintResponseDto
            {
                Message = "Your complaint has been submitted and is waiting for admin review."
            }));
        }

        [Authorize(Roles = "Admin,Teacher")]
        [HttpGet("complaints")]
        public async Task<ActionResult<ApiResponse<PagedResult<ComplaintDTO>>>> ListComplaints(
            [FromQuery] Domain.CourseManagement.Enum.ComplaintStatus? status,
            [FromQuery] int pageIndex = 1,
            [FromQuery] int pageSize = 10)
        {
            if (pageSize > 100) pageSize = 100;
            if (pageSize <= 0) pageSize = 10;
            if (pageIndex <= 0) pageIndex = 1;

            var complaints = await mediator.Send(new GetComplaintsQuery
            {
                Status = status,
                PageIndex = pageIndex,
                PageSize = pageSize
            }, HttpContext.RequestAborted);
            return Ok(ApiResponse<PagedResult<ComplaintDTO>>.Success(complaints));
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("complaints/{id:guid}")]
        public async Task<ActionResult<ApiResponse<ReviewComplaintResponseDto>>> GetComplaintDetailForReview(Guid id)
        {
            var response = await BuildComplaintReviewResponse(id, "Complaint detail loaded.");
            return Ok(ApiResponse<ReviewComplaintResponseDto>.Success(response));
        }

        [Authorize(Roles = "Admin")]
        [HttpPost("complaints/review")]
        public async Task<ActionResult<ApiResponse<ReviewComplaintResponseDto>>> ReviewComplaint([FromBody] ReviewComplaintRequestDto request)
        {
            await mediator.Send(new ReviewComplaintCommand
            {
                ComplaintID = request.ComplaintID,
                IsApproved = request.IsApproved,
                AdminNote = request.AdminNote
            });

            var response = await BuildComplaintReviewResponse(request.ComplaintID, "Complaint reviewed successfully.");
            return Ok(ApiResponse<ReviewComplaintResponseDto>.Success(response));
        }

        /// <summary>Starts a new version of a published course, as a copy of the one students learn from now.</summary>
        [Authorize(Roles = "Teacher")]
        [HttpPost("{id:guid}/draft")]
        public async Task<ActionResult<ApiResponse<Guid>>> StartDraft([FromRoute] Guid id, [FromQuery] Guid? basedOn = null)
        {
            var versionId = await mediator.Send(new Application.Features.Courses.Drafts.StartCourseDraftCommand { CourseID = id, BasedOnVersionID = basedOn }, HttpContext.RequestAborted);
            return Ok(ApiResponse<Guid>.Success(versionId));
        }

        /// <summary>
        /// What a version changes against another (default: the one waiting for a review, or being worked on, against the one on sale).
        /// Administrators, and the teacher of the course.
        /// </summary>
        [Authorize(Roles = "Admin,Teacher")]
        [HttpGet("{id:guid}/versions/diff")]
        public async Task<ActionResult<ApiResponse<Application.Results.CourseVersionDiffDTO>>> VersionDiff(
            Guid id, [FromQuery] Guid? from = null, [FromQuery] Guid? to = null)
        {
            var result = await mediator.Send(new Application.Features.Courses.Queries.GetVersionDiff.GetCourseVersionDiffQuery
            {
                CourseID = id,
                FromVersionID = from,
                ToVersionID = to
            }, HttpContext.RequestAborted);
            return Ok(ApiResponse<Application.Results.CourseVersionDiffDTO>.Success(result));
        }

        /// <summary>How course versions are doing: waiting for review, review time, rejections, students on an old version.</summary>
        [Authorize(Roles = "Admin")]
        [HttpGet("versions/stats")]
        public async Task<ActionResult<ApiResponse<Application.Features.Courses.Queries.GetVersionStats.CourseVersionStatsDTO>>> VersionStats()
        {
            var result = await mediator.Send(new Application.Features.Courses.Queries.GetVersionStats.GetCourseVersionStatsQuery(), HttpContext.RequestAborted);
            return Ok(ApiResponse<Application.Features.Courses.Queries.GetVersionStats.CourseVersionStatsDTO>.Success(result));
        }

        /// <summary>Sends the draft of a new version to the administrators.</summary>
        [Authorize(Roles = "Teacher")]
        [HttpPost("{id:guid}/submit")]
        public async Task<ActionResult<ApiResponse<string>>> SubmitDraft([FromRoute] Guid id)
        {
            await mediator.Send(new Application.Features.Courses.Drafts.SubmitCourseDraftCommand { CourseID = id }, HttpContext.RequestAborted);
            return Ok(ApiResponse<string>.Success("Version submitted for review."));
        }

        [Authorize(Roles = "Teacher")]
        [HttpPost("{id:guid}/resubmit")]
        public async Task<ActionResult<ApiResponse<string>>> ResubmitCourse([FromRoute] Guid id)
        {
            await mediator.Send(new Application.Features.Courses.ResubmitCourse.ResubmitCourseCommand { CourseID = id }, HttpContext.RequestAborted);
            return Ok(ApiResponse<string>.Success("Course submitted for review again."));
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("review/{id:guid}")]
        public async Task<ActionResult<ApiResponse<ReviewCourseResponseDto>>> GetCourseForReview(Guid id)
        {
            var response = await BuildCourseReviewResponse(id, "Course loaded for review.");
            return Ok(ApiResponse<ReviewCourseResponseDto>.Success(response));
        }

        [Authorize(Roles = "Admin")]
        [HttpPost("review")]
        public async Task<ActionResult<ApiResponse<ReviewCourseResponseDto>>> ReviewCourse([FromBody] ReviewCourseRequestDto request)
        {
            var command = API.Helpers.RequestMapper.ToCommand(request);
            await mediator.Send(command);

            await courseHub.Clients.All.SendAsync("CourseReviewed", request.CourseID);

            var response = await BuildCourseReviewResponse(request.CourseID, "Course reviewed successfully.");
            return Ok(ApiResponse<ReviewCourseResponseDto>.Success(response));
        }

        private async Task<ReviewComplaintResponseDto> BuildComplaintReviewResponse(Guid complaintId, string message)
        {
            var complaint = await mediator.Send(new GetComplaintDetailQuery { ComplaintID = complaintId }, HttpContext.RequestAborted);
            var course = await mediator.Send(new GetCourseDetailQuery { CourseID = complaint.CourseID }, HttpContext.RequestAborted);

            return new ReviewComplaintResponseDto
            {
                Complaint = complaint,
                Course = course,
                Message = message
            };
        }

        private async Task<ReviewCourseResponseDto> BuildCourseReviewResponse(Guid courseId, string message)
        {
            var course = await mediator.Send(new GetCourseDetailQuery { CourseID = courseId }, HttpContext.RequestAborted);
            var policies = await mediator.Send(new GetPoliciesQuery(), HttpContext.RequestAborted);

            return new ReviewCourseResponseDto
            {
                Course = course,
                Policies = policies,
                Message = message
            };
        }
    }
}
