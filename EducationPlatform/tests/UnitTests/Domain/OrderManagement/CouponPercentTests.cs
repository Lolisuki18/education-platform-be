using Domain.Exceptions;
using Domain.OrderManagement.Aggregate;
using FluentAssertions;
using System;
using Xunit;

namespace UnitTests.DomainTests.OrderManagement
{
    public class CouponPercentTests
    {
        private static Coupon Percent(int percent, Guid? courseId = null) =>
            new(Guid.NewGuid(), "SAVE", "d", 0m, DateTime.UtcNow.AddDays(1), DateTime.UtcNow.AddDays(5), 10, percent, courseId);

        [Theory]
        [InlineData(25, 10000, 2500)]
        [InlineData(100, 10000, 10000)]
        [InlineData(33, 1000, 330)]
        [InlineData(10, 0, 0)]
        public void APercentageCoupon_TakesThatShareOffThePrice(int percent, decimal price, decimal expected) =>
            Percent(percent).DiscountFor(price).Should().Be(expected);

        [Fact]
        public void AFixedCoupon_NeverTakesMoreThanThePrice()
        {
            var coupon = new Coupon(Guid.NewGuid(), "FIXED", "d", 50000m, DateTime.UtcNow.AddDays(1), DateTime.UtcNow.AddDays(5), 10);
            coupon.DiscountFor(20000m).Should().Be(20000m);
            coupon.DiscountFor(80000m).Should().Be(50000m);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(101)]
        [InlineData(-5)]
        public void APercentageOutsideOneToHundred_IsRefused(int percent)
        {
            Action act = () => Percent(percent);
            act.Should().Throw<DomainException>();
        }

        [Fact]
        public void ACouponCanBeTiedToACourse_ButNotToAnEmptyId()
        {
            var course = Guid.NewGuid();
            Percent(10, course).CourseID.Should().Be(course);
            Percent(10).CourseID.Should().BeNull();

            Action act = () => Percent(10, Guid.Empty);
            act.Should().Throw<DomainException>();
        }

        [Fact]
        public void UpdatingAPercentageCoupon_KeepsOrChangesThePercentage_AndIgnoresTheAmount()
        {
            var coupon = Percent(20);
            coupon.UpdateDetails("new", 999m, DateTime.UtcNow.AddDays(1), DateTime.UtcNow.AddDays(9), 5);
            coupon.DiscountPercent.Should().Be(20);
            coupon.DiscountAmount.Should().Be(0m);

            coupon.UpdateDetails("new", 0m, DateTime.UtcNow.AddDays(1), DateTime.UtcNow.AddDays(9), 5, 35);
            coupon.DiscountPercent.Should().Be(35);
        }
    }
}
