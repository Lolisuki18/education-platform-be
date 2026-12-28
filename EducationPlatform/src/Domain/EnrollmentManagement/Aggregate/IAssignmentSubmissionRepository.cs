using Domain.Common.Interfaces;

namespace Domain.EnrollmentManagement.Aggregate
{
    public interface IAssignmentSubmissionRepository : IGenericRepository<AssignmentSubmission>
    {
        /// <summary>Removes everything the student wrote (used when their account is erased).</summary>
        Task DeleteAllForStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

        /// <summary>The (tracked) submission of this enrollment for this assignment, if there is one.</summary>
        /// <summary>Stores the file of a submission, replacing the earlier one; saved with the unit of work.</summary>
        Task SaveAttachmentAsync(Guid submissionId, byte[] data, CancellationToken cancellationToken = default);

        Task<AssignmentSubmission?> FindAsync(Guid enrollmentId, Guid assignmentId, CancellationToken cancellationToken = default);
    }
}
