using API.Models.Common;
using Application.Features.Certificates;
using Asp.Versioning;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>Certificates of completion: the student gets one when they finish a course, anybody can check a code.</summary>
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api")]
    [Route("api/v{version:apiVersion}")]
    public class CertificatesController : ControllerBase
    {
        private readonly IMediator mediator;

        public CertificatesController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        /// <summary>Issues the certificate of a finished course (asking again returns the same one). 400 until the course is finished.</summary>
        [Authorize(Roles = "Student")]
        [HttpPost("enrollments/{enrollmentId:guid}/certificate")]
        public async Task<ActionResult<ApiResponse<CertificateDTO>>> Issue(Guid enrollmentId)
        {
            var result = await mediator.Send(new IssueCertificateCommand { EnrollmentID = enrollmentId }, HttpContext.RequestAborted);
            return Ok(ApiResponse<CertificateDTO>.Success(result));
        }

        [Authorize(Roles = "Student")]
        [HttpGet("enrollments/{enrollmentId:guid}/certificate")]
        public async Task<ActionResult<ApiResponse<CertificateDTO>>> GetMine(Guid enrollmentId)
        {
            var result = await mediator.Send(new GetMyCertificateQuery { EnrollmentID = enrollmentId }, HttpContext.RequestAborted);
            return Ok(ApiResponse<CertificateDTO>.Success(result));
        }

        /// <summary>Checks a certificate code (public): who finished which course, and when.</summary>
        [AllowAnonymous]
        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(API.Extensions.RateLimitPolicies.Lookup)]
        [HttpGet("certificates/{code}")]
        public async Task<ActionResult<ApiResponse<CertificateVerificationDTO>>> Verify(string code)
        {
            var result = await mediator.Send(new VerifyCertificateQuery { Code = code }, HttpContext.RequestAborted);
            return Ok(ApiResponse<CertificateVerificationDTO>.Success(result));
        }
    }
}
