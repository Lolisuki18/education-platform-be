using Asp.Versioning;
using API.Models.Common;
using API.Models.Orders;
using Application.Features.Orders.Commands.ResolveDuplicatePayment;
using Application.Features.Orders.Queries.GetDuplicatePayments;
using Application.Results;
using Domain.OrderManagement.Enum;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// The refund worklist: payments that arrived for a course the student already had. The money is returned by an
    /// administrator in the PayOS dashboard (there is no refund API), then recorded here so nothing is refunded twice or forgotten.
    /// </summary>
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api/v{version:apiVersion}/admin/payments/duplicates")]
    [Authorize(Roles = "Admin")]
    public class AdminPaymentsController : ControllerBase
    {
        private readonly IMediator mediator;

        public AdminPaymentsController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        /// <summary>Duplicate payments, newest first. <c>status</c> = Open | Refunded | Dismissed; omit for all.</summary>
        [HttpGet]
        public async Task<ActionResult<ApiResponse<PagedResult<DuplicatePaymentDTO>>>> List(
            [FromQuery] DuplicatePaymentStatus? status = null, [FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 10)
        {
            var result = await mediator.Send(new GetDuplicatePaymentsQuery
            {
                Status = status,
                PageIndex = pageIndex,
                PageSize = pageSize
            }, HttpContext.RequestAborted);

            return Ok(ApiResponse<PagedResult<DuplicatePaymentDTO>>.Success(result));
        }

        /// <summary>Records that the money was returned to the student; <c>note</c> is the refund reference (transfer id).</summary>
        [HttpPost("{id:guid}/refund")]
        public async Task<ActionResult<ApiResponse>> MarkRefunded(Guid id, [FromBody] ResolveDuplicatePaymentRequestDto request)
        {
            await mediator.Send(new ResolveDuplicatePaymentCommand { DuplicatePaymentID = id, Refunded = true, Note = request.Note });
            return Ok(ApiResponse.Success("Refund recorded."));
        }

        /// <summary>Records that no refund is due; <c>note</c> is the reason.</summary>
        [HttpPost("{id:guid}/dismiss")]
        public async Task<ActionResult<ApiResponse>> Dismiss(Guid id, [FromBody] ResolveDuplicatePaymentRequestDto request)
        {
            await mediator.Send(new ResolveDuplicatePaymentCommand { DuplicatePaymentID = id, Refunded = false, Note = request.Note });
            return Ok(ApiResponse.Success("Duplicate payment dismissed."));
        }
    }
}
