using Domain.EnrollmentManagement.Aggregate;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Implementation
{
    public class WishlistRepository : GenericRepository<WishlistItem>, IWishlistRepository
    {
        public WishlistRepository(EducationPlatformDBContext context) : base(context) { }

        public Task<bool> ExistsAsync(Guid studentId, Guid courseId, CancellationToken cancellationToken = default) =>
            context.WishlistItems.AnyAsync(w => w.StudentID == studentId && w.CourseID == courseId, cancellationToken);

        public Task DeleteAllForStudentAsync(Guid studentId, CancellationToken cancellationToken = default) =>
            context.WishlistItems.Where(w => w.StudentID == studentId).ExecuteDeleteAsync(cancellationToken);

        public async Task<bool> RemoveAsync(Guid studentId, Guid courseId, CancellationToken cancellationToken = default) =>
            await context.WishlistItems.Where(w => w.StudentID == studentId && w.CourseID == courseId).ExecuteDeleteAsync(cancellationToken) > 0;
    }
}
