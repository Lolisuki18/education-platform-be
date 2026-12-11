using System;

namespace API.Models.Coupons
{
    public class CreateCouponRequest
    {
        public string Code { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal DiscountAmount { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime ExpiredDate { get; set; }
        public int MaxUsage { get; set; }

        /// <summary>1-100: take a percentage off instead of DiscountAmount (which is then ignored).</summary>
        public int? DiscountPercent { get; set; }

        /// <summary>Only for this course; leave empty for any course.</summary>
        public Guid? CourseID { get; set; }
    }

    public class UpdateCouponRequest
    {
        public string Description { get; set; } = string.Empty;
        public decimal DiscountAmount { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime ExpiredDate { get; set; }
        public int MaxUsage { get; set; }

        /// <summary>For a percentage coupon: the new percentage (omit to keep it).</summary>
        public int? DiscountPercent { get; set; }
    }

    public class UpdateCouponStatusRequest
    {
        public bool IsActive { get; set; }
    }
}
