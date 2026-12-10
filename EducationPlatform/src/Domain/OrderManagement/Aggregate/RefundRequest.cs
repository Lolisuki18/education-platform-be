using Domain.CourseManagement.Aggregate;
using Domain.Exceptions;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Enum;

namespace Domain.OrderManagement.Aggregate
{
    /// <summary>
    /// A student asks for their money back after buying a course (within a short window, before they have done much of it).
    /// As with <see cref="DuplicatePayment"/>, the money itself is returned by an administrator in the PayOS dashboard (there is
    /// no refund API) and then recorded here; approving also takes the course away from the student.
    /// </summary>
    public class RefundRequest
    {
        public const int MaxReasonLength = 1000;
        public const int MaxNoteLength = 500;

        public Guid RefundRequestID { get; private set; }
        public Guid OrderID { get; private set; }
        public Guid StudentID { get; private set; }
        public Guid CourseID { get; private set; }

        /// <summary>What the student paid (platform + teacher share of the order).</summary>
        public decimal Amount { get; private set; }

        public string Reason { get; private set; }
        public RefundStatus Status { get; private set; }
        public DateTime RequestedAt { get; private set; }

        public DateTime? ResolvedAt { get; private set; }
        public Guid? ResolvedByUserID { get; private set; }

        /// <summary>The refund reference (transfer id) when approved, or why it was refused.</summary>
        public string? ResolutionNote { get; private set; }

        public Order Order { get; private set; } = null!;
        public User Student { get; private set; } = null!;
        public Course Course { get; private set; } = null!;

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected RefundRequest() { }
#pragma warning restore CS8618

        public RefundRequest(Guid orderId, Guid studentId, Guid courseId, decimal amount, string reason, DateTime requestedAt)
        {
            if (orderId == Guid.Empty || studentId == Guid.Empty || courseId == Guid.Empty)
                throw new DomainException("A refund request needs its order, student and course.");
            if (amount <= 0)
                throw new DomainException("There is nothing to refund on an order that was free.");
            if (string.IsNullOrWhiteSpace(reason))
                throw new DomainException("Tell us why you want a refund.");
            if (reason.Trim().Length > MaxReasonLength)
                throw new DomainException($"The reason cannot be longer than {MaxReasonLength} characters.");

            RefundRequestID = Guid.NewGuid();
            OrderID = orderId;
            StudentID = studentId;
            CourseID = courseId;
            Amount = amount;
            Reason = reason.Trim();
            Status = RefundStatus.Pending;
            RequestedAt = requestedAt;
        }

        /// <summary>The money was returned; <paramref name="reference"/> is the transfer id.</summary>
        public void Approve(Guid adminId, string reference, DateTime now) =>
            Resolve(RefundStatus.Approved, adminId, reference, "An approved refund needs its reference (transfer id).", now);

        public void Reject(Guid adminId, string reason, DateTime now) =>
            Resolve(RefundStatus.Rejected, adminId, reason, "Refusing needs a reason.", now);

        private void Resolve(RefundStatus status, Guid adminId, string note, string missingNoteMessage, DateTime now)
        {
            if (Status != RefundStatus.Pending)
                throw new DomainException($"This refund request was already {Status.ToString().ToLowerInvariant()}.");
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

    public interface IRefundRequestRepository : Domain.Common.Interfaces.IGenericRepository<RefundRequest>
    {
        Task<bool> ExistsForOrderAsync(Guid orderId, CancellationToken cancellationToken = default);
    }
}
