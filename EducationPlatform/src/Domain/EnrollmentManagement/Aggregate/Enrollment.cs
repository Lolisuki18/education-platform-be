using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.ValueObject;
using Domain.Exceptions;
using Domain.EnrollmentManagement.Entity;
using Domain.EnrollmentManagement.Enum;

namespace Domain.EnrollmentManagement.Aggregate
{
    public class Enrollment
    {
        #region Attributes
        #endregion

        #region Properties
        public Guid EnrollmentID { get; private set; }
        public EnrollmentStatus Status { get; private set; }
        public DateTime EnrolledAt { get; private set; }
        public DateTime? CompletedAt { get; private set; }

        /// <summary>The last time the student watched or answered something; study reminders are based on it.</summary>
        public DateTime? LastActivityAt { get; private set; }

        /// <summary>When the last study reminder was sent: one per idle period.</summary>
        public DateTime? LastReminderAt { get; private set; }

        public Guid StudentID { get; private set; }
        public Guid CourseID { get; private set; }

        /// <summary>
        /// The version of the course the student enrolled on and keeps learning from, whatever is published later.
        /// It is filled in when the enrollment is saved (see EnrollmentVersionPinInterceptor).
        /// </summary>
        public Guid CourseVersionID { get; private set; }

        public CourseProgress CourseProgress { get; private set; } = null!;
        public Course Course { get; private set; } = null!;
        #endregion

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected Enrollment() { }
#pragma warning restore CS8618

        public Enrollment(
            Guid enrollmentId,
            Guid studentId,
            Guid courseId,
            DateTime? enrolledAt)
        {
            if (enrollmentId == Guid.Empty)
                throw new DomainException(
                    "Enrollment ID cannot be empty");

            if (studentId == Guid.Empty)
                throw new DomainException(
                    "Student ID cannot be empty");

            if (courseId == Guid.Empty)
                throw new DomainException(
                    "Course ID cannot be empty");

            EnrollmentID = enrollmentId;
            Status = EnrollmentStatus.Active;
            EnrolledAt = enrolledAt ?? DateTime.UtcNow;
            StudentID = studentId;
            CourseID = courseId;

            CourseProgress = new CourseProgress(Guid.NewGuid(), enrollmentId);
        }

        #region Methods
        /// <summary>
        /// The student moves to another version of the course (the one on sale now) and keeps what they did on the parts the two
        /// versions share. The completion rate has to be recalculated against the new version afterwards.
        /// </summary>
        public void MoveToVersion(Guid courseVersionId, ContentMap map)
        {
            if (courseVersionId == Guid.Empty)
                throw new DomainException("Course version ID cannot be empty");

            if (courseVersionId == CourseVersionID)
                throw new DomainException("The enrollment is already on this version.");

            CourseProgress?.MoveTo(map);
            CourseVersionID = courseVersionId;
        }

        public void RecordActivity() => LastActivityAt = DateTime.UtcNow;

        public void RecordReminder() => LastReminderAt = DateTime.UtcNow;

        public void CompleteEnrollment(DateTime? completedAt)
        {
            CompletedAt = completedAt ?? DateTime.UtcNow;
        }
        #endregion
    }
}

