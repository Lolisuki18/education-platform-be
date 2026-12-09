using Domain.CourseManagement.Enum;
using Domain.Exceptions;

namespace Domain.CourseManagement.Entity
{
    /// <summary>
    /// One version of the content (chapters, lessons, quizzes) of a course. A published version is never changed again:
    /// students are pinned to the version they enrolled on, so their progress keeps pointing at what they learned from.
    /// </summary>
    public class CourseVersion
    {
        public Guid CourseVersionID { get; private set; }
        public Guid CourseID { get; private set; }

        /// <summary>1 for the first version, counting up.</summary>
        public int Number { get; private set; }

        public CourseVersionStatus Status { get; private set; }
        public string? AdminNote { get; private set; }
        public DateTime CreatedAt { get; private set; }
        public DateTime? SubmittedAt { get; private set; }
        public DateTime? RejectedAt { get; private set; }
        public DateTime? PublishedAt { get; private set; }

        /// <summary>
        /// Counts the changes made to this version. It is a concurrency token: two people changing the same version at the same
        /// time cannot both be saved, and an editor can say which revision they were looking at.
        /// </summary>
        public int Revision { get; private set; }

        /// <summary>When an administrator decided on this version, and whether they approved it. Not set by a complaint taking a course down.</summary>
        public DateTime? ReviewedAt { get; private set; }
        public bool? ReviewApproved { get; private set; }

        // Changes to the details of the course made in this version: they replace the course's own once the version is approved
        public string? PendingTitle { get; private set; }
        public string? PendingDescription { get; private set; }
        public string? PendingPrerequisites { get; private set; }
        public string? PendingLearningOutcomes { get; private set; }
        public Guid? PendingGradeID { get; private set; }
        public Guid? PendingSubjectID { get; private set; }
        public string? PendingThumbnailName { get; private set; }

        public bool HasPendingDetails => PendingTitle != null;
        public bool HasPendingChanges => HasPendingDetails || PendingThumbnailName != null;

        // EF Core calls this constructor and then fills the properties
        protected CourseVersion() { }

        public CourseVersion(Guid courseVersionId, Guid courseId, int number, CourseVersionStatus status, DateTime createdAt)
        {
            if (courseVersionId == Guid.Empty)
                throw new DomainException("Course version ID cannot be empty");

            if (courseId == Guid.Empty)
                throw new DomainException("Course ID cannot be empty");

            if (number <= 0)
                throw new DomainException("Course version number must be greater than zero");

            CourseVersionID = courseVersionId;
            CourseID = courseId;
            Number = number;
            Status = status;
            CreatedAt = createdAt;
            if (status == CourseVersionStatus.InReview)
                SubmittedAt = createdAt;
        }

        /// <summary>
        /// A version still on its way to being published: a draft, one waiting for a review, or one sent back before it ever
        /// went live. A version that was published once is never open again: students are learning from it.
        /// </summary>
        public bool IsOpen =>
            Status is CourseVersionStatus.Draft or CourseVersionStatus.InReview
            || (Status == CourseVersionStatus.Rejected && PublishedAt == null);

        internal void MarkReviewed(DateTime at, bool approved)
        {
            ReviewedAt = at;
            ReviewApproved = approved;
        }

        internal void SetPendingDetails(string title, string description, string? prerequisites, string? learningOutcomes, Guid gradeId, Guid subjectId)
        {
            PendingTitle = title;
            PendingDescription = description;
            PendingPrerequisites = prerequisites;
            PendingLearningOutcomes = learningOutcomes;
            PendingGradeID = gradeId;
            PendingSubjectID = subjectId;
        }

        internal void SetPendingThumbnail(string thumbnailName) => PendingThumbnailName = thumbnailName;

        internal void ClearPending()
        {
            PendingTitle = null;
            PendingDescription = null;
            PendingPrerequisites = null;
            PendingLearningOutcomes = null;
            PendingGradeID = null;
            PendingSubjectID = null;
            PendingThumbnailName = null;
        }

        /// <summary>The content of the version was changed.</summary>
        internal void Touch() => Revision++;

        internal void Submit(DateTime at)
        {
            Revision++;
            Status = CourseVersionStatus.InReview;
            SubmittedAt = at;
            RejectedAt = null;
        }

        internal void Reject(DateTime at, string? adminNote)
        {
            Revision++;
            Status = CourseVersionStatus.Rejected;
            RejectedAt = at;
            AdminNote = adminNote;
        }

        internal void Publish(DateTime at, string? adminNote)
        {
            Revision++;
            Status = CourseVersionStatus.Published;
            PublishedAt = at;
            RejectedAt = null;
            AdminNote = adminNote;
        }

        internal void Supersede() => Status = CourseVersionStatus.Superseded;
    }
}
