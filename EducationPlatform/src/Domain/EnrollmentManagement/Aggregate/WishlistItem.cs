using Domain.Common.Interfaces;
using Domain.Exceptions;

namespace Domain.EnrollmentManagement.Aggregate
{
    /// <summary>A course a student saved to look at later. One per student and course.</summary>
    public class WishlistItem
    {
        public Guid WishlistItemID { get; private set; }
        public Guid StudentID { get; private set; }
        public Guid CourseID { get; private set; }
        public DateTime AddedAt { get; private set; }

        // EF Core calls this constructor and then fills the properties
        protected WishlistItem() { }

        public WishlistItem(Guid studentId, Guid courseId, DateTime? addedAt = null)
        {
            if (studentId == Guid.Empty || courseId == Guid.Empty)
                throw new DomainException("A wishlist item needs a student and a course");

            WishlistItemID = Guid.NewGuid();
            StudentID = studentId;
            CourseID = courseId;
            AddedAt = addedAt ?? DateTime.UtcNow;
        }
    }

    public interface IWishlistRepository : IGenericRepository<WishlistItem>
    {
        Task<bool> ExistsAsync(Guid studentId, Guid courseId, CancellationToken cancellationToken = default);

        Task DeleteAllForStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

        /// <summary>Removes it if it is there; returns whether it was.</summary>
        Task<bool> RemoveAsync(Guid studentId, Guid courseId, CancellationToken cancellationToken = default);
    }
}
