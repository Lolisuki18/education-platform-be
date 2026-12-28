using Asp.Versioning;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using API.Models.Common;
using API.Models.Coupons;
using API.Helpers;
using Application.Features.Coupons.Queries.GetCoupons;
using Application.Features.Coupons.Queries.GetCouponById;
using Application.Features.Coupons.Queries.GetAvailableCoupons;
using Application.Features.Coupons;
using Application.Features.Coupons.Commands.CreateCoupon;
using Application.Features.Coupons.Commands.UpdateCoupon;
using Application.Features.Coupons.Commands.UpdateCouponStatus;
using Application.Results;
using Domain.OrderManagement.Enum;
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
    [Route("api")]
    [Route("api/v{version:apiVersion}")]
    public class CouponController : ControllerBase
    {
        private readonly IMediator mediator;

        public CouponController(IMediator mediator)
        {
            this.mediator = mediator;
        }

        [OutputCache(PolicyName = OutputCachePolicies.PublicListing)]
        [AllowAnonymous]
        [HttpGet("coupons/available")]
        public async Task<ActionResult<ApiResponse<IEnumerable<CouponDTO>>>> GetAvailableCoupons()
        {
            var result = await mediator.Send(new GetAvailableCouponsQuery(), HttpContext.RequestAborted);
            return Ok(ApiResponse<IEnumerable<CouponDTO>>.Success(result));
        }

        [Authorize(Roles = "Teacher")]
        [HttpGet("teacher/coupons")]
        public async Task<ActionResult<ApiResponse<List<CouponDTO>>>> GetOwnCoupons()
        {
            var result = await mediator.Send(new GetTeacherCouponsQuery(), HttpContext.RequestAborted);
            return Ok(ApiResponse<List<CouponDTO>>.Success(result));
        }

        /// <summary>A coupon for one of your courses. The discount comes out of your share, not the platform's.</summary>
        [Authorize(Roles = "Teacher")]
        [HttpPost("teacher/coupons")]
        public async Task<ActionResult<ApiResponse<Guid>>> CreateOwnCoupon([FromBody] CreateTeacherCouponCommand command)
        {
            var id = await mediator.Send(command, HttpContext.RequestAborted);
            return StatusCode(201, ApiResponse<Guid>.Success(id, "Coupon created successfully", 201));
        }

        [Authorize(Roles = "Teacher")]
        [HttpPut("teacher/coupons/{id:guid}/status")]
        public async Task<ActionResult<ApiResponse>> SetOwnCouponStatus(Guid id, [FromBody] UpdateCouponStatusRequest request)
        {
            await mediator.Send(new SetTeacherCouponStatusCommand { CouponID = id, IsActive = request.IsActive }, HttpContext.RequestAborted);
            return Ok(ApiResponse.Success("Coupon status updated successfully"));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpGet("admin/coupons")]
        public async Task<ActionResult<ApiResponse<PagedResult<CouponDTO>>>> GetCoupons(
            [FromQuery] int pageIndex = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null,
            [FromQuery] bool? isActive = null,
            [FromQuery] CouponType? type = null)
        {
            var result = await mediator.Send(new GetCouponsQuery
            {
                PageIndex = pageIndex,
                PageSize = pageSize,
                Search = search,
                IsActive = isActive,
                Type = type
            }, HttpContext.RequestAborted);
            return Ok(ApiResponse<PagedResult<CouponDTO>>.Success(result));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpGet("admin/coupons/{id}")]
        public async Task<ActionResult<ApiResponse<CouponDTO>>> GetCouponDetails(Guid id)
        {
            var result = await mediator.Send(new GetCouponByIdQuery { CouponId = id }, HttpContext.RequestAborted);
            return Ok(ApiResponse<CouponDTO>.Success(result));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpPost("admin/coupons")]
        public async Task<ActionResult<ApiResponse<Guid>>> CreateCoupon([FromBody] CreateCouponRequest request)
        {
            var command = new CreateCouponCommand
            {
                Code = request.Code,
                Description = request.Description,
                DiscountAmount = request.DiscountAmount,
                StartDate = request.StartDate,
                ExpiredDate = request.ExpiredDate,
                MaxUsage = request.MaxUsage,
                DiscountPercent = request.DiscountPercent,
                CourseID = request.CourseID
            };
            var id = await mediator.Send(command);
            return StatusCode(201, ApiResponse<Guid>.Success(id, "Coupon created successfully", 201));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpPut("admin/coupons/{id}")]
        public async Task<ActionResult<ApiResponse>> UpdateCoupon(Guid id, [FromBody] UpdateCouponRequest request)
        {
            var command = new UpdateCouponCommand
            {
                CouponId = id,
                Description = request.Description,
                DiscountAmount = request.DiscountAmount,
                StartDate = request.StartDate,
                ExpiredDate = request.ExpiredDate,
                MaxUsage = request.MaxUsage,
                DiscountPercent = request.DiscountPercent
            };
            await mediator.Send(command);
            return Ok(ApiResponse.Success("Coupon updated successfully"));
        }

        [Authorize(Policy = Policies.AdminOnly)]
        [HttpPut("admin/coupons/{id}/status")]
        public async Task<ActionResult<ApiResponse>> UpdateCouponStatus(Guid id, [FromBody] UpdateCouponStatusRequest request)
        {
            var command = new UpdateCouponStatusCommand
            {
                CouponId = id,
                IsActive = request.IsActive
            };
            await mediator.Send(command);
            return Ok(ApiResponse.Success("Coupon status updated successfully"));
        }
    }
}
