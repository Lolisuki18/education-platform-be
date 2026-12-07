using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Enum;
using Domain.EnrollmentManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Infrastructure.Persistence.Interceptors
{
    /// <summary>
    /// Pins every new enrollment to the version of its course that is on sale at that moment. It is done here, where
    /// enrollments are saved, so that no way of creating one (a payment, a free order, a seed) can forget it.
    /// </summary>
    public class EnrollmentVersionPinInterceptor : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context != null)
                await PinAsync(eventData.Context, cancellationToken);

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        private static async Task PinAsync(DbContext context, CancellationToken cancellationToken)
        {
            var unpinned = context.ChangeTracker.Entries<Enrollment>()
                .Where(e => e.State == EntityState.Added && e.Entity.CourseVersionID == Guid.Empty)
                .ToList();
            if (unpinned.Count == 0)
                return;

            var courseIds = unpinned.Select(e => e.Entity.CourseID).Distinct().ToList();

            // Versions created in this same save are not in the database yet
            var versions = context.ChangeTracker.Entries<CourseVersion>()
                .Where(e => courseIds.Contains(e.Entity.CourseID))
                .Select(e => e.Entity)
                .ToList();

            var known = versions.Select(v => v.CourseVersionID).ToHashSet();
            var stored = await context.Set<CourseVersion>()
                .AsNoTracking()
                .Where(v => courseIds.Contains(v.CourseID))
                .ToListAsync(cancellationToken);
            versions.AddRange(stored.Where(v => !known.Contains(v.CourseVersionID)));

            foreach (var entry in unpinned)
            {
                var forCourse = versions.Where(v => v.CourseID == entry.Entity.CourseID).ToList();

                // The published version; a course that is not on sale yet (a seed, a test) gets its latest one
                var version = forCourse.FirstOrDefault(v => v.Status == CourseVersionStatus.Published)
                    ?? forCourse.OrderByDescending(v => v.Number).FirstOrDefault();

                if (version != null)
                    entry.Property(e => e.CourseVersionID).CurrentValue = version.CourseVersionID;
            }
        }
    }
}
