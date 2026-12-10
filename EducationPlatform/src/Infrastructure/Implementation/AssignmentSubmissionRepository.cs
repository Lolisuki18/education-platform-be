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

        public Task<AssignmentSubmission?> FindAsync(Guid enrollmentId, Guid assignmentId, CancellationToken cancellationToken = default) =>
            context.AssignmentSubmissions.FirstOrDefaultAsync(s => s.EnrollmentID == enrollmentId && s.AssignmentID == assignmentId, cancellationToken);
    }
}
