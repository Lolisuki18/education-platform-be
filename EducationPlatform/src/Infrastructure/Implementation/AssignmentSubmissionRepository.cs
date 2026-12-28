using Domain.EnrollmentManagement.Aggregate;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Implementation
{
    public class AssignmentSubmissionRepository : GenericRepository<AssignmentSubmission>, IAssignmentSubmissionRepository
    {
        public AssignmentSubmissionRepository(EducationPlatformDBContext context) : base(context) { }

        public Task DeleteAllForStudentAsync(Guid studentId, CancellationToken cancellationToken = default) =>
            context.AssignmentSubmissions.Where(s => s.StudentID == studentId).ExecuteDeleteAsync(cancellationToken);

        public async Task SaveAttachmentAsync(Guid submissionId, byte[] data, CancellationToken cancellationToken = default)
        {
            var existing = await context.SubmissionAttachments.FindAsync(new object[] { submissionId }, cancellationToken);
            if (existing == null)
                context.SubmissionAttachments.Add(new SubmissionAttachment(submissionId, data));
            else
                existing.Replace(data);
        }

        public Task<AssignmentSubmission?> FindAsync(Guid enrollmentId, Guid assignmentId, CancellationToken cancellationToken = default) =>
            context.AssignmentSubmissions.FirstOrDefaultAsync(s => s.EnrollmentID == enrollmentId && s.AssignmentID == assignmentId, cancellationToken);
    }
}
