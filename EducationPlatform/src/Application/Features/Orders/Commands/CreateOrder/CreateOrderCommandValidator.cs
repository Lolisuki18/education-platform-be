using FluentValidation;

namespace Application.Features.Orders.Commands.CreateOrder
{
    public class CreateOrderCommandValidator : AbstractValidator<CreateOrderCommand>
    {
        /// <summary>Coupons that can be stacked on one order, so a pile of coupons cannot turn a course into a free one.</summary>
        public const int MaxCouponsPerOrder = 3;

        public CreateOrderCommandValidator()
        {
            RuleFor(x => x.CourseID)
                .NotEmpty().WithMessage("CourseID is required.");

            RuleFor(x => x.CouponIds)
                .Must(ids => ids == null || ids.Distinct().Count() <= MaxCouponsPerOrder)
                .WithMessage($"An order accepts at most {MaxCouponsPerOrder} coupons.");

            RuleForEach(x => x.CouponIds)
                .NotEmpty().WithMessage("CouponId cannot be empty.");
        }
    }
}
