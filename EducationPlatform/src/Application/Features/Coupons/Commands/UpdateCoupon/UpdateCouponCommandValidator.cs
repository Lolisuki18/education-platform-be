using FluentValidation;
using System;

namespace Application.Features.Coupons.Commands.UpdateCoupon
{
    public class UpdateCouponCommandValidator : AbstractValidator<UpdateCouponCommand>
    {
        public UpdateCouponCommandValidator()
        {
            RuleFor(x => x.CouponId)
                .NotEmpty().WithMessage("Coupon ID is required.");

            // A percentage coupon ignores the amount, and the handler's domain check tells the two kinds apart
            RuleFor(x => x.DiscountPercent)
                .InclusiveBetween(1, 100).WithMessage("The discount percentage must be between 1 and 100.")
                .When(x => x.DiscountPercent.HasValue);

            RuleFor(x => x.MaxUsage)
                .GreaterThan(0).WithMessage("Maximum usage count must be greater than zero.");

            RuleFor(x => x.StartDate)
                .LessThan(x => x.ExpiredDate).WithMessage("Start date must be earlier than expiration date.");
        }
    }
}
