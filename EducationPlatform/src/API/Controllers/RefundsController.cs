using API.Models.Common;
using Application.Features.Refunds;
using Application.Results;
using Asp.Versioning;
using Domain.OrderManagement.Enum;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers
{
    /// <summary>
    /// Refunds. A student asks within a short window and before doing much of the course; an administrator returns the money in
    /// the PayOS dashboard (there is no refund API) and records it here, which also takes the course off the student's account.
    /// </summary>
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api")]
    [Route("api/v{version:apiVersion}")]
    public class RefundsController : ControllerBase
    {
        private readonly IMediator mediator;

        public RefundsController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        public class RefundReasonRequest
        {
            public string Reason { get; set; } = string.Empty;
        }

        public class RefundNoteRequest
        {
            /// <summary>The refund reference (transfer id) when approving; the reason when refusing.</summary>
            public string Note { get; set; } = string.Empty;
        }

        [Authorize(Roles = "Student")]
        [HttpPost("orders/{orderId:guid}/refund-request")]
        public async Task<ActionResult<ApiResponse<Guid>>> Request(Guid orderId, [FromBody] RefundReasonRequest request)
        {
            var id = await mediator.Send(new RequestRefundCommand { OrderID = orderId, Reason = request.Reason }, HttpContext.RequestAborted);
            return Ok(ApiResponse<Guid>.Success(id));
        }

        [Authorize(Roles = "Student")]
        [HttpGet("refund-requests/mine")]
        public async Task<ActionResult<ApiResponse<List<RefundRequestDTO>>>> Mine()
        {
            var result = await mediator.Send(new GetMyRefundRequestsQuery(), HttpContext.RequestAborted);
            return Ok(ApiResponse<List<RefundRequestDTO>>.Success(result));
        }

        /// <summary>The refund worklist, oldest first. <c>status</c> = Pending | Approved | Rejected; omit for all.</summary>
        [Authorize(Roles = "Admin")]
        [HttpGet("admin/refunds")]
        public async Task<ActionResult<ApiResponse<PagedResult<RefundRequestDTO>>>> List(
            [FromQuery] RefundStatus? status = null, [FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 10)
        {
            var result = await mediator.Send(new GetRefundRequestsQuery { Status = status, PageIndex = pageIndex, PageSize = pageSize }, HttpContext.RequestAborted);
            return Ok(ApiResponse<PagedResult<RefundRequestDTO>>.Success(result));
        }

        /// <summary>Records that the money was returned (<c>note</c> = transfer id). The order becomes Refunded and the student loses the course.</summary>
        [Authorize(Roles = "Admin")]
        [HttpPost("admin/refunds/{id:guid}/approve")]
        public async Task<ActionResult<ApiResponse>> Approve(Guid id, [FromBody] RefundNoteRequest request)
        {
            await mediator.Send(new ResolveRefundRequestCommand { RefundRequestID = id, Approve = true, Note = request.Note }, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("Refund recorded."));
        }

        /// <summary>Refuses the request (<c>note</c> = why). The student keeps the course.</summary>
        [Authorize(Roles = "Admin")]
        [HttpPost("admin/refunds/{id:guid}/reject")]
        public async Task<ActionResult<ApiResponse>> Reject(Guid id, [FromBody] RefundNoteRequest request)
        {
            await mediator.Send(new ResolveRefundRequestCommand { RefundRequestID = id, Approve = false, Note = request.Note }, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("Refund request declined."));
        }
    }
}
