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

        /// <summary>
        /// The certificate as a page to print or save as PDF (public, like the check: the code is the secret). A QR code on it
        /// points back to the check, so whoever gets the paper can verify it.
        /// </summary>
        [AllowAnonymous]
        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(API.Extensions.RateLimitPolicies.Lookup)]
        [HttpGet("certificates/{code}/document")]
        public async Task<IActionResult> Document(string code)
        {
            var certificate = await mediator.Send(new VerifyCertificateQuery { Code = code }, HttpContext.RequestAborted);
            var verifyUrl = $"{Request.Scheme}://{Request.Host}/api/certificates/{Uri.EscapeDataString(certificate.Code)}";

            // Nothing on the page needs a script or an outside resource: say so, in case a name ever slipped through
            Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; img-src data:";
            return Content(API.Helpers.CertificateDocument.Render(certificate, verifyUrl), "text/html; charset=utf-8");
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
