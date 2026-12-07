using Asp.Versioning;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using API.Models.Common;
using API.Models.Academic;
using API.Helpers;
using Application.Features.Academic.Queries.GetGrades;
using Application.Features.Academic.Queries.GetSubjects;
using Application.Features.Academic.Commands.CreateGrade;
using Application.Features.Academic.Commands.UpdateGrade;
using Application.Features.Academic.Commands.DeactivateGrade;
using Application.Features.Academic.Commands.CreateSubject;
using Application.Features.Academic.Commands.UpdateSubject;
using Application.Features.Academic.Commands.DeactivateSubject;
using Application.Results;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using API.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace API.Controllers
{
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api/academic")]
    [Route("api/v{version:apiVersion}/academic")]
    public class AcademicController : ControllerBase
    {
        private readonly IMediator mediator;

        public AcademicController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        [OutputCache(PolicyName = OutputCachePolicies.PublicListing)]
        [AllowAnonymous]
        [HttpGet("grades")]
        public async Task<ActionResult<ApiResponse<IEnumerable<GradeDTO>>>> GetGrades([FromQuery] bool includeInactive = false)
        {
            if (includeInactive && !User.IsInRole("Admin"))
            {
                return this.ErrorResponse(StatusCodes.Status403Forbidden, "Forbidden: Only Admin can view inactive grades.");
            }

            var result = await mediator.Send(new GetGradesQuery { IncludeInactive = includeInactive }, HttpContext.RequestAborted);
            return Ok(ApiResponse<IEnumerable<GradeDTO>>.Success(result));
        }

        [OutputCache(PolicyName = OutputCachePolicies.PublicListing)]
        [AllowAnonymous]
        [HttpGet("subjects")]
        public async Task<ActionResult<ApiResponse<IEnumerable<SubjectDTO>>>> GetSubjects([FromQuery] bool includeInactive = false)
        {
            if (includeInactive && !User.IsInRole("Admin"))
            {
                return this.ErrorResponse(StatusCodes.Status403Forbidden, "Forbidden: Only Admin can view inactive subjects.");
            }

            var result = await mediator.Send(new GetSubjectsQuery { IncludeInactive = includeInactive }, HttpContext.RequestAborted);
            return Ok(ApiResponse<IEnumerable<SubjectDTO>>.Success(result));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpPost("grades")]
        public async Task<ActionResult<ApiResponse<Guid>>> CreateGrade([FromBody] CreateGradeRequestDto request)
        {
            var command = new CreateGradeCommand { Name = request.Name };
            var result = await mediator.Send(command);
            return Ok(ApiResponse<Guid>.Success(result, "Grade created successfully."));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpPut("grades/{id:guid}")]
        public async Task<ActionResult<ApiResponse>> UpdateGrade(Guid id, [FromBody] UpdateGradeRequestDto request)
        {
            var command = new UpdateGradeCommand
            {
                GradeID = id,
                Name = request.Name,
                IsActive = request.IsActive
            };
            await mediator.Send(command);
            return Ok(ApiResponse.Success("Grade updated successfully."));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpDelete("grades/{id:guid}")]
        public async Task<ActionResult<ApiResponse>> DeactivateGrade(Guid id)
        {
            await mediator.Send(new DeactivateGradeCommand { GradeID = id });
            return Ok(ApiResponse.Success("Grade deactivated successfully."));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpPost("subjects")]
        public async Task<ActionResult<ApiResponse<Guid>>> CreateSubject([FromBody] CreateSubjectRequestDto request)
        {
            var command = new CreateSubjectCommand { Code = request.Code, Name = request.Name };
            var result = await mediator.Send(command);
            return Ok(ApiResponse<Guid>.Success(result, "Subject created successfully."));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpPut("subjects/{id:guid}")]
        public async Task<ActionResult<ApiResponse>> UpdateSubject(Guid id, [FromBody] UpdateSubjectRequestDto request)
        {
            var command = new UpdateSubjectCommand
            {
                SubjectID = id,
                Code = request.Code,
                Name = request.Name,
                IsActive = request.IsActive
            };
            await mediator.Send(command);
            return Ok(ApiResponse.Success("Subject updated successfully."));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpDelete("subjects/{id:guid}")]
        public async Task<ActionResult<ApiResponse>> DeactivateSubject(Guid id)
        {
            await mediator.Send(new DeactivateSubjectCommand { SubjectID = id });
            return Ok(ApiResponse.Success("Subject deactivated successfully."));
        }
    }
}
