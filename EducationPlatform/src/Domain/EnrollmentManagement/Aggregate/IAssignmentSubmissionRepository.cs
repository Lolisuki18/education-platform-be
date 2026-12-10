using Domain.Common.Interfaces;

namespace Domain.EnrollmentManagement.Aggregate
{
    public interface IAssignmentSubmissionRepository : IGenericRepository<AssignmentSubmission>
    {
        /// <summary>Removes everything the student wrote (used when their account is erased).</summary>
        Task DeleteAllForStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

        /// <summary>The (tracked) submission of this enrollment for this assignment, if there is one.</summary>
        Task<AssignmentSubmission?> FindAsync(Guid enrollmentId, Guid assignmentId, CancellationToken cancellationToken = default);
    }
}
