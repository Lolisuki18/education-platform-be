using Domain.CourseManagement.Aggregate;
using Domain.Exceptions;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Enum;

namespace Domain.OrderManagement.Aggregate
{
    /// <summary>
    /// A student paid for a course they already had (two payment links, or a late payment of a cancelled order).
    /// The enrollment is untouched, but the money has to go back: this is the worklist for that.
    /// Refunds are made by an administrator in the PayOS dashboard (PayOS has no refund API we can call), then recorded here.
    /// </summary>
    public class DuplicatePayment
    {
        public const int MaxNoteLength = 500;

        public Guid DuplicatePaymentID { get; private set; }
        public Guid OrderID { get; private set; }
        public Guid StudentID { get; private set; }
        public Guid CourseID { get; private set; }

        /// <summary>What the student paid (platform + teacher share of the order).</summary>
        public decimal Amount { get; private set; }

        public DateTime DetectedAt { get; private set; }
        public DuplicatePaymentStatus Status { get; private set; }

        public DateTime? ResolvedAt { get; private set; }
        public Guid? ResolvedByUserID { get; private set; }

        /// <summary>The refund reference (bank transfer id, PayOS refund id) or the reason for dismissing.</summary>
        public string? ResolutionNote { get; private set; }

        public Order Order { get; private set; } = null!;
        public User Student { get; private set; } = null!;
        public Course Course { get; private set; } = null!;

        // EF Core
        protected DuplicatePayment() { }

        public DuplicatePayment(Guid orderId, Guid studentId, Guid courseId, decimal amount, DateTime detectedAt)
        {
            if (orderId == Guid.Empty || studentId == Guid.Empty || courseId == Guid.Empty)
                throw new DomainException("A duplicate payment needs its order, student and course.");
            if (amount < 0)
                throw new DomainException("The amount cannot be negative.");

            DuplicatePaymentID = Guid.NewGuid();
            OrderID = orderId;
            StudentID = studentId;
            CourseID = courseId;
            Amount = amount;
            DetectedAt = detectedAt;
            Status = DuplicatePaymentStatus.Open;
        }

        public void MarkRefunded(Guid adminId, string reference, DateTime now) =>
            Resolve(DuplicatePaymentStatus.Refunded, adminId, reference, "A refund needs its reference (transfer id).", now);

        public void Dismiss(Guid adminId, string reason, DateTime now) =>
            Resolve(DuplicatePaymentStatus.Dismissed, adminId, reason, "Dismissing needs a reason.", now);

        private void Resolve(DuplicatePaymentStatus status, Guid adminId, string note, string missingNoteMessage, DateTime now)
        {
            if (Status != DuplicatePaymentStatus.Open)
                throw new DomainException($"This duplicate payment was already {Status.ToString().ToLowerInvariant()}.");
            if (adminId == Guid.Empty)
                throw new DomainException("The administrator is required.");
            if (string.IsNullOrWhiteSpace(note))
                throw new DomainException(missingNoteMessage);
            if (note.Trim().Length > MaxNoteLength)
                throw new DomainException($"The note cannot be longer than {MaxNoteLength} characters.");

            Status = status;
            ResolvedAt = now;
            ResolvedByUserID = adminId;
            ResolutionNote = note.Trim();
        }
    }

    public interface IDuplicatePaymentRepository : Domain.Common.Interfaces.IGenericRepository<DuplicatePayment>
    {
        Task<bool> ExistsForOrderAsync(Guid orderId, CancellationToken cancellationToken = default);
    }
}
