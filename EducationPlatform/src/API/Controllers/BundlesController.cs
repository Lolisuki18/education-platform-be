using API.Models.Common;
using API.Models.Orders;
using Application.Features.Bundles;
using Application.Options;
using Asp.Versioning;
using Domain.OrderManagement.Enum;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace API.Controllers
{
    /// <summary>Several courses of one teacher sold together.</summary>
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api")]
    [Route("api/v{version:apiVersion}")]
    public class BundlesController : ControllerBase
    {
        private readonly IMediator mediator;
        private readonly PayOSOptions payOSOptions;

        public BundlesController(IMediator mediator, IOptions<PayOSOptions> payOSOptions)
        {
            this.mediator = mediator;
            this.payOSOptions = payOSOptions.Value;
        }

        [AllowAnonymous]
        [HttpGet("bundles")]
        public async Task<ActionResult<ApiResponse<List<BundleDTO>>>> List()
        {
            var result = await mediator.Send(new GetBundlesQuery(), HttpContext.RequestAborted);
            return Ok(ApiResponse<List<BundleDTO>>.Success(result));
        }

        /// <summary>Buys every course of the bundle with one payment. A refund returns the whole bundle.</summary>
        [Authorize(Roles = "Student")]
        [HttpPost("bundles/{bundleId:guid}/orders")]
        public async Task<ActionResult<ApiResponse<CreateOrderResponseDto>>> Buy(Guid bundleId)
        {
            var order = await mediator.Send(new BuyBundleCommand { BundleID = bundleId }, HttpContext.RequestAborted);
            var requiresPayment = order.Status == OrderStatus.Created;

            return Ok(ApiResponse<CreateOrderResponseDto>.Success(new CreateOrderResponseDto
            {
                CheckoutUrl = requiresPayment ? order.CheckoutUrl ?? string.Empty : $"{payOSOptions.FrontendUrl.TrimEnd('/')}/student?payment=success",
                RequiresPayment = requiresPayment
            }, "Order created successfully"));
        }

        [Authorize(Roles = "Teacher")]
        [HttpGet("teacher/bundles")]
        public async Task<ActionResult<ApiResponse<List<BundleDTO>>>> Mine()
        {
            var result = await mediator.Send(new GetBundlesQuery { Mine = true }, HttpContext.RequestAborted);
            return Ok(ApiResponse<List<BundleDTO>>.Success(result));
        }

        [Authorize(Roles = "Teacher")]
        [HttpPost("teacher/bundles")]
        public async Task<ActionResult<ApiResponse<Guid>>> Create([FromBody] CreateBundleCommand command)
        {
            var id = await mediator.Send(command, HttpContext.RequestAborted);
            return StatusCode(201, ApiResponse<Guid>.Success(id, "Bundle created.", 201));
        }

        [Authorize(Roles = "Teacher")]
        [HttpPut("teacher/bundles/{bundleId:guid}/status")]
        public async Task<ActionResult<ApiResponse>> SetStatus(Guid bundleId, [FromQuery, Microsoft.AspNetCore.Mvc.ModelBinding.BindRequired] bool isActive)
        {
            await mediator.Send(new SetBundleStatusCommand { BundleID = bundleId, IsActive = isActive }, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("Saved."));
        }
    }
}
