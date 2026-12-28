using Domain.Common.Interfaces;
using Domain.Exceptions;

namespace Domain.EnrollmentManagement.Aggregate
{
    /// <summary>A private note a student keeps on a lesson, optionally at a moment of its video.</summary>
    public class LessonNote
    {
        public const int MaxBodyLength = 2000;

        public Guid NoteID { get; private set; }
        public Guid StudentID { get; private set; }
        public Guid CourseID { get; private set; }

        /// <summary>The original lesson, shared by every version of the course, so notes survive an upgrade.</summary>
        public Guid LessonKey { get; private set; }
        public string Body { get; private set; } = string.Empty;
        public int? AtSecond { get; private set; }
        public DateTime CreatedAt { get; private set; }
        public DateTime? UpdatedAt { get; private set; }

        // EF Core calls this constructor and then fills the properties
        protected LessonNote() { }

        public LessonNote(Guid studentId, Guid courseId, Guid lessonKey, string body, int? atSecond)
        {
            if (studentId == Guid.Empty || courseId == Guid.Empty || lessonKey == Guid.Empty)
                throw new DomainException("A note needs a student, a course and a lesson");

            NoteID = Guid.NewGuid();
            StudentID = studentId;
            CourseID = courseId;
            LessonKey = lessonKey;
            CreatedAt = DateTime.UtcNow;
            Set(body, atSecond);
        }

        public void Edit(string body, int? atSecond)
        {
            Set(body, atSecond);
            UpdatedAt = DateTime.UtcNow;
        }

        private void Set(string body, int? atSecond)
        {
            if (string.IsNullOrWhiteSpace(body) || body.Trim().Length > MaxBodyLength)
                throw new DomainException($"A note needs 1 to {MaxBodyLength} characters");
            if (atSecond < 0)
                throw new DomainException("The video moment cannot be negative");

            Body = body.Trim();
            AtSecond = atSecond;
        }
    }

    public interface ILessonNoteRepository : IGenericRepository<LessonNote>
    {
        void Remove(LessonNote note);

        Task DeleteAllForStudentAsync(Guid studentId, CancellationToken cancellationToken = default);
    }
}
