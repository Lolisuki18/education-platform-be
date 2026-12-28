using Mediation;
using Application.Results;
using Domain.Common.Interfaces;
using Application.Mapping;
using Application.Common;
using Application.Exceptions;
using Domain.OrderManagement.Aggregate;
using Domain.OrderManagement.Enum;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Application.Features.Orders.Commands.FinishOrder
{
    public class FinishOrderCommand : IRequest<OrderDTO>
    {
        public long OrderCode { get; set; }

        /// <summary>Amount reported by the payment gateway. When set it must match the order total.</summary>
        public long? PaidAmount { get; set; }
    }

    public class FinishOrderCommandHandler : IRequestHandler<FinishOrderCommand, OrderDTO>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;
        private readonly ILogger<FinishOrderCommandHandler> _logger;

        public FinishOrderCommandHandler(
            IUnitOfWork unitOfWork,
            IMapper mapper,
            ILogger<FinishOrderCommandHandler> logger)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _logger = logger;
        }

        public async Task<OrderDTO> Handle(FinishOrderCommand request, CancellationToken cancellationToken)
        {
            // Validate order existence
            var order = await _unitOfWork
                .GetRepository<IOrderRepository>()
                .GetOrderByOrderCode(request.OrderCode, cancellationToken);

            if (order == null)
                throw new NotFoundException($"Order with code: {request.OrderCode} not found.");

            var orderRepository = _unitOfWork.GetRepository<IOrderRepository>();

            // A bundle is several orders paid with one code
            var orders = order.BundleID == null
                ? new List<Order> { order }
                : await orderRepository.GetOrdersByOrderCode(request.OrderCode, cancellationToken);

            // Gateways retry and the browser redirect races the webhook: finishing twice must be harmless. A retry that
            // arrives after a refund must not give the course back either
            var unpaid = orders.Where(o => o.Status is OrderStatus.Created or OrderStatus.Cancelled).ToList();
            if (unpaid.Count == 0)
            {
                return _mapper.Map<OrderDTO>(order);
            }

            if (request.PaidAmount.HasValue && request.PaidAmount.Value != (long)Math.Round(orders.Sum(o => o.TotalAmount)))
            {
                throw new BadRequestException(
                    $"Paid amount {request.PaidAmount.Value} does not match the total of order {request.OrderCode}.");
            }

            if (order.Status == OrderStatus.Cancelled)
            {
                _logger.LogWarning(
                    "Order {OrderCode} was cancelled before its payment arrived; activating it because the student paid.",
                    order.OrderCode);

                // Cancelling gave the coupons back, but the student paid the discounted price: take them again,
                // otherwise the same discount could be used a second time.
                foreach (var coupon in await orderRepository.GetCouponsByIds(order.CouponIds, cancellationToken))
                {
                    if (coupon.CanBeApplied())
                    {
                        coupon.MarkAsUsed();
                    }
                    else
                    {
                        // Somebody else took the last use meanwhile; the payment is real, so the order still stands
                        _logger.LogWarning(
                            "Coupon {CouponId} could not be taken again for late-paid order {OrderCode}: it is no longer available.",
                            coupon.CouponID, order.OrderCode);
                    }
                }
            }

            // Apply domain: update order status and raise OrderPaidEvent
            foreach (var part in unpaid)
                part.StudentPaid(null);

            // Apply persistence. A concurrent change (expiry sweeper, another delivery) throws on purpose: PayOS gets a
            // failure and retries against the fresh order, instead of believing a payment was applied when it was not
            await _unitOfWork.BeginTransactionAsync();
            foreach (var part in unpaid)
                await orderRepository.UpdateAsync(part.OrderID, part, cancellationToken);
            await _unitOfWork.CommitAsync(order.StudentID.ToString());

            PlatformMetrics.OrdersPaid.Add(unpaid.Count);

            return _mapper.Map<OrderDTO>(order);
        }
    }
}
