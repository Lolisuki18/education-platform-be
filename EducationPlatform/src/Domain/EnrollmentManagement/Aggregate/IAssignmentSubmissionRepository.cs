using Domain.Common.Interfaces;

namespace Domain.EnrollmentManagement.Aggregate
{
    public interface IAssignmentSubmissionRepository : IGenericRepository<AssignmentSubmission>
    {
        /// <summary>The (tracked) submission of this enrollment for this assignment, if there is one.</summary>
        Task<AssignmentSubmission?> FindAsync(Guid enrollmentId, Guid assignmentId, CancellationToken cancellationToken = default);
    }
}
