using Domain.EnrollmentManagement.Aggregate;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Implementation
{
    public class LessonNoteRepository : GenericRepository<LessonNote>, ILessonNoteRepository
    {
        public LessonNoteRepository(EducationPlatformDBContext context) : base(context) { }

        public void Remove(LessonNote note) => context.LessonNotes.Remove(note);

        public Task DeleteAllForStudentAsync(Guid studentId, CancellationToken cancellationToken = default) =>
            context.LessonNotes.Where(n => n.StudentID == studentId).ExecuteDeleteAsync(cancellationToken);
    }
}
