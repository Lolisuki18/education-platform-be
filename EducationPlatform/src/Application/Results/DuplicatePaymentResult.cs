using Domain.OrderManagement.Enum;

namespace Application.Results
{
    public class DuplicatePaymentDTO
    {
        public Guid DuplicatePaymentID { get; set; }
        public Guid OrderID { get; set; }
        public long OrderCode { get; set; }
        public Guid StudentID { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public string StudentEmail { get; set; } = string.Empty;
        public Guid CourseID { get; set; }
        public string CourseTitle { get; set; } = string.Empty;

        /// <summary>What the student paid for the course they already had.</summary>
        public decimal Amount { get; set; }

        public DateTime DetectedAt { get; set; }
        public DuplicatePaymentStatus Status { get; set; }
        public DateTime? ResolvedAt { get; set; }
        public Guid? ResolvedByUserID { get; set; }
        public string? ResolutionNote { get; set; }
    }
}
