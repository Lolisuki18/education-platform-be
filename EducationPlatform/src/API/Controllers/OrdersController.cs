using Asp.Versioning;
using API.Helpers;
using Application.Results;
using Application.Features.Courses.Queries.GetCourseDetail;
using Application.Features.Orders.Queries.GetMyCoupons;
using Application.Features.Orders.Queries.GetOrders;
using Application.Features.Orders.Commands.CreateOrder;
using Application.Features.Orders.Commands.ProcessPayOSReturn;
using Application.Features.Orders.Commands.ProcessPayOSWebhook;
using Application.Options;
using API.Models.Orders;
using API.Models.Common;
using Mediation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Domain.OrderManagement.Enum;

namespace API.Controllers
{
    [ApiController]
    [ApiVersion("1.0")]
    [ApiVersion("2.0")]
    [Route("api/orders")]
    [Route("api/v{version:apiVersion}/orders")]
    public class OrdersController : ControllerBase
    {
        private readonly IMediator mediator;
        private readonly PayOSOptions payOSOptions;

        public OrdersController(
            IMediator mediator,
            IOptions<PayOSOptions> payOSOptions)
        {
            this.mediator = mediator;
            this.payOSOptions = payOSOptions.Value;
        }

        /// <summary>A PayOS notification is a small JSON document; anything bigger is not from PayOS.</summary>
        private const long WebhookMaxBodyBytes = 64 * 1024;

        private string FrontendUrl => payOSOptions.FrontendUrl.TrimEnd('/');

        [Authorize]
        [HttpGet("coupons")]
        public async Task<ActionResult<ApiResponse<IEnumerable<CouponDTO>>>> ListCoupons()
        {
            var coupons = await mediator.Send(new GetMyCouponsQuery(), HttpContext.RequestAborted);
            return Ok(ApiResponse<IEnumerable<CouponDTO>>.Success(coupons));
        }

        [Authorize]
        [HttpGet]
        [MapToApiVersion("1.0")]
        public async Task<ActionResult<ApiResponse<PagedResult<OrderDTO>>>> ListOrders([FromQuery] ListOrdersRequestDto request)
        {
            var orders = await mediator.Send(ToQuery(request), HttpContext.RequestAborted);

            return Ok(ApiResponse<PagedResult<OrderDTO>>.Success(orders));
        }

        /// <summary>v2: the paid state is called "Paid" (v1: "Pending").</summary>
        [Authorize]
        [HttpGet]
        [MapToApiVersion("2.0")]
        public async Task<ActionResult<ApiResponse<PagedResult<OrderV2Dto>>>> ListOrdersV2([FromQuery] ListOrdersRequestDto request)
        {
            var orders = await mediator.Send(ToQuery(request), HttpContext.RequestAborted);

            var page = new PagedResult<OrderV2Dto>
            {
                Items = orders.Items.Select(OrderV2Dto.From).ToList().AsReadOnly(),
                PageIndex = orders.PageIndex,
                PageSize = orders.PageSize,
                TotalItems = orders.TotalItems
            };

            return Ok(ApiResponse<PagedResult<OrderV2Dto>>.Success(page));
        }

        private static GetOrdersQuery ToQuery(ListOrdersRequestDto request) => new()
        {
            OrderStatus = API.Helpers.OrderStatusFilter.Parse(request.Status),
            PageIndex = request.PageIndex,
            PageSize = request.PageSize
        };

        [Authorize]
        [HttpGet("course/{courseId:guid}")]
        public async Task<ActionResult<ApiResponse<CourseDetailDTO>>> GetCourseForOrder(Guid courseId)
        {
            var course = await mediator.Send(new GetCourseDetailQuery { CourseID = courseId }, HttpContext.RequestAborted);
            return Ok(ApiResponse<CourseDetailDTO>.Success(course));
        }

        [Authorize(Roles = "Student")]
        [HttpPost]
        public async Task<ActionResult<ApiResponse<CreateOrderResponseDto>>> CreateOrder([FromBody] CreateOrderRequestDto request)
        {
            var order = await mediator.Send(new CreateOrderCommand
            {
                CourseID = request.CourseId,
                CouponIds = request.SelectedCouponIds
            });

            // A free (or fully discounted) order is paid already: send the client to the same place a payment would
            var requiresPayment = order.Status == OrderStatus.Created;

            return Ok(ApiResponse<CreateOrderResponseDto>.Success(new CreateOrderResponseDto
            {
                CheckoutUrl = requiresPayment
                    ? order.CheckoutUrl ?? string.Empty
                    : $"{FrontendUrl}/student?payment=success",
                RequiresPayment = requiresPayment
            }, "Order created successfully"));
        }

        /// <summary>Where PayOS sends the browser after the payment page. Verifies the signature, then redirects to the frontend.</summary>
        [AllowAnonymous]
        [HttpGet("return")]
        public async Task<IActionResult> ReturnOrder([FromQuery] ProcessPayOSReturnCommand request)
        {
            var result = await mediator.Send(request);

            if (!result.IsSignatureValid)
            {
                return this.ErrorResponse(StatusCodes.Status400BadRequest, "Security verification failed. Invalid signature.");
            }

            return Redirect(result.IsSuccess
                ? $"{FrontendUrl}/student?payment=success"
                : $"{FrontendUrl}/student?payment=cancelled");
        }

        /// <summary>
        /// PayOS server-to-server notification. Failures surface as 5xx on purpose so PayOS retries delivery.
        /// </summary>
        [AllowAnonymous]
        [RequestSizeLimit(WebhookMaxBodyBytes)]
        [HttpPost("webhook")]
        public async Task<IActionResult> HandleWebhook()
        {
            // The attribute above makes Kestrel stop a body that streams past the limit; a declared length can be refused up front
            if (Request.ContentLength > WebhookMaxBodyBytes)
                return StatusCode(StatusCodes.Status413PayloadTooLarge, new { code = "99", desc = "Payload too large" });

            using var reader = new StreamReader(Request.Body);
            var body = await reader.ReadToEndAsync();

            var result = await mediator.Send(new ProcessPayOSWebhookCommand { Body = body });

            return result switch
            {
                PayOSWebhookResult.InvalidSignature => BadRequest(new { code = "99", desc = "Invalid signature" }),
                PayOSWebhookResult.Malformed => BadRequest(new { code = "99", desc = "Malformed payload" }),
                _ => Ok(new { code = "00", desc = "success" })
            };
        }
    }
}
