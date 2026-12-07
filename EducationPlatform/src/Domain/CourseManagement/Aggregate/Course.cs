using Domain.AcademicManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Enum;
using Domain.CourseManagement.ValueObject;
using Domain.Exceptions;
using Domain.IdentityManagement.Aggregate;
using Domain.Common;

namespace Domain.CourseManagement.Aggregate
{
    public class Course : BaseEntity
    {
        #region Attributes
        private readonly List<ViolatedPolicy> violatedPolicies = new();
        private readonly List<Chapter> chapters = new();
        private readonly List<CourseVersion> versions = new();
        #endregion

        #region Properties
        public Guid CourseID { get; private set; }
        public string Title { get; private set; }
        public string Description { get; private set; }
        public CourseStatus Status { get; private set; }
        public CoursePrice Price { get; private set; }
        public string? ThumbnailName { get; private set; }
        public string Slug { get; private set; }
        public string? Prerequisites { get; private set; }
        public string? LearningOutcomes { get; private set; }
        public DateTime? RejectedAt { get; private set; }
        public string? AdminNote { get; private set; }
        public DateTime? PublishedAt { get; private set; }
        public DateTime CreatedAt { get; private set; }

        public Guid TeacherID { get; private set; }
        public Guid GradeID { get; private set; }
        public Guid SubjectID { get; private set; }

        public User Teacher { get; private set; } = null!;
        public Grade Grade { get; private set; } = null!;
        public Subject Subject { get; private set; } = null!;

        public IReadOnlyCollection<ViolatedPolicy> ViolatedPolicies
        {
            get { return violatedPolicies.AsReadOnly(); }
        }

        /// <summary>The chapters of every version of the course; use <see cref="ChaptersOf"/> to get those of one.</summary>
        public IReadOnlyCollection<Chapter> Chapters
        {
            get { return chapters.AsReadOnly(); }
        }

        public IReadOnlyCollection<CourseVersion> Versions
        {
            get { return versions.AsReadOnly(); }
        }

        /// <summary>The version new students get (needs <see cref="Versions"/> to be loaded).</summary>
        public CourseVersion? LiveVersion => versions.FirstOrDefault(v => v.Status == CourseVersionStatus.Published);

        /// <summary>The version the teacher can still change or that waits for a review, if there is one.</summary>
        public CourseVersion? WorkingVersion => versions.FirstOrDefault(v => v.IsOpen);

        public IEnumerable<Chapter> ChaptersOf(Guid courseVersionId) =>
            chapters.Where(c => c.CourseVersionID == courseVersionId);
        #endregion

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected Course() { }
#pragma warning restore CS8618

        public Course(
            Guid courseId,
            string title,
            string description,
            decimal? price,
            string thumbnailName,
            string? slug,
            string prerequisites,
            string learningOutcomes,
            Guid teacherId,
            Guid gradeId,
            Guid subjectId,
            DateTime? createdAt)
        {
            if (courseId == Guid.Empty)
                throw new DomainException("Course ID cannot be empty");

            if (teacherId == Guid.Empty)
                throw new DomainException("Teacher ID cannot be empty");

            if (gradeId == Guid.Empty)
                throw new DomainException("Grade ID cannot be empty");

            if (subjectId == Guid.Empty)
                throw new DomainException("Subject ID cannot be empty");

            if (string.IsNullOrWhiteSpace(title))
                throw new DomainException("Title is required");

            if (string.IsNullOrWhiteSpace(description))
                throw new DomainException("Description is required");

            CourseID = courseId;
            Title = title.Trim();
            Description = description.Trim();
            Status = CourseStatus.InReview;
            Price = price.HasValue ? CoursePrice.Paid(price.Value) : CoursePrice.Free();
            ThumbnailName = thumbnailName;
            Slug = Domain.Common.Slugs.Create(slug, title);
            Prerequisites = prerequisites?.Trim();
            LearningOutcomes = learningOutcomes?.Trim();
            TeacherID = teacherId;
            GradeID = gradeId;
            SubjectID = subjectId;
            CreatedAt = createdAt ?? DateTime.UtcNow;

            // A new course is submitted right away: its first version is the one the administrators review
            versions.Add(new CourseVersion(Guid.NewGuid(), CourseID, 1, CourseVersionStatus.InReview, CreatedAt));

            AddDomainEvent(new Events.CourseCreatedEvent(CourseID, Title));
        }

        /// <summary>
        /// Starts a new version as a copy of the latest one that was published, for the teacher to change without touching
        /// what students are learning from. A course has at most one version being worked on.
        /// </summary>
        public CourseVersion StartDraft(Guid teacherId)
        {
            if (teacherId != TeacherID)
                throw new DomainException("Only the teacher of the course can start a new version");

            if (WorkingVersion != null)
                throw new DomainException("The course already has a version being worked on");

            var basis = versions.Where(v => v.PublishedAt != null).OrderByDescending(v => v.Number).FirstOrDefault()
                ?? throw new DomainException("A new version can only be started from a course that has been published");

            var draft = new CourseVersion(Guid.NewGuid(), CourseID, versions.Max(v => v.Number) + 1, CourseVersionStatus.Draft, DateTime.UtcNow);
            versions.Add(draft);

            foreach (var chapter in ChaptersOf(basis.CourseVersionID).ToList())
            {
                chapters.Add(chapter.CloneFor(draft.CourseVersionID));
            }

            return draft;
        }

        /// <summary>The teacher sends the draft to the administrators.</summary>
        public void SubmitDraft(Guid teacherId)
        {
            if (teacherId != TeacherID)
                throw new DomainException("Only the teacher of the course can submit a new version");

            var draft = versions.FirstOrDefault(v => v.Status == CourseVersionStatus.Draft)
                ?? throw new DomainException("The course has no draft to submit");

            if (!ChaptersOf(draft.CourseVersionID).Any())
                throw new DomainException("A version needs at least one chapter");

            draft.Submit(DateTime.UtcNow);
            SyncStatus();
            AddDomainEvent(new Events.CourseVersionSubmittedEvent(CourseID, Title, draft.Number));
        }

        /// <summary>The teacher asks for a rejected version to be reviewed again.</summary>
        public void Resubmit(Guid teacherId)
        {
            if (teacherId != TeacherID)
                throw new DomainException("Only the teacher of the course can submit it again");

            var rejected = versions.Where(v => v.Status == CourseVersionStatus.Rejected).OrderByDescending(v => v.Number).FirstOrDefault()
                ?? throw new DomainException("Only a rejected course can be submitted again");

            rejected.Submit(DateTime.UtcNow);
            RejectedAt = null;
            SyncStatus();
            AddDomainEvent(new Events.CourseResubmittedEvent(CourseID, Title));
        }

        public void UpdateTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                throw new DomainException("Title is required");
            Title = title.Trim();
        }

        #region Methods
        public Chapter AddChapter(string title, string description, int order)
        {
            if (string.IsNullOrWhiteSpace(title))
                throw new DomainException("Chapter title is required");

            var version = WorkingVersion
                ?? throw new DomainException("The course has no version open for editing");

            var chapter = new Chapter(
                Guid.NewGuid(),
                description,
                title.Trim(),
                order,
                CourseID,
                version.CourseVersionID
            );

            chapters.Add(chapter);

            return chapter;
        }

        public List<ViolatedPolicy> ReviewCourse(
            List<Guid>? violatedPolicyIds,
            List<(Guid violatedChapterId, string adminNote)>? violatedChapterNotes,
            string? adminNote,
            Guid adminId)
        {
            var hasViolatedChapters = violatedChapterNotes?.Any() == true;
            var hasViolatedPolicies = violatedPolicyIds?.Any() == true;

            if (hasViolatedChapters && !hasViolatedPolicies)
                throw new DomainException(
                    "A violated chapter must be associated with at least one violated policy.");

            // The version waiting for a review; with none waiting the administrator is judging the one that is live
            var target = ReviewTarget
                ?? throw new DomainException("The course has no version to review");

            AdminNote = adminNote;

            // Only the chapters of the reviewed version are marked: the others belong to versions students may be learning from
            var reviewedChapters = ChaptersOf(target.CourseVersionID).ToList();
            foreach (var chapter in reviewedChapters)
            {
                chapter.NoteAsNonViolated();
            }

            if (hasViolatedChapters)
            {
                foreach (var (chapterId, note) in violatedChapterNotes!)
                {
                    var chapter = reviewedChapters.FirstOrDefault(l => l.ChapterID == chapterId)
                                 ?? throw new DomainException(
                                     $"Violated chapter with ID: {chapterId} is not found");

                    chapter.NoteAsViolated(note);
                }
            }

            // Clear existing violated policies
            violatedPolicies.Clear();

            var now = DateTime.UtcNow;
            if (hasViolatedPolicies)
            {
                foreach (var policyId in violatedPolicyIds!.Distinct())
                {
                    violatedPolicies.Add(new ViolatedPolicy(Guid.NewGuid(), policyId, CourseID));
                }

                target.Reject(now, adminNote);
                RejectedAt = now;
            }
            else
            {
                PublishVersion(target, now, adminNote);
            }

            SyncStatus();

            // The teacher is told how this review went, which is not always what the course looks like now
            // (a rejected new version leaves the published one on sale)
            var outcome = target.Status == CourseVersionStatus.Published ? CourseStatus.Published : CourseStatus.Rejected;
            AddDomainEvent(new Events.CourseReviewedEvent(CourseID, Title, outcome, adminId, TeacherID));

            return violatedPolicies;
        }

        /// <summary>A complaint took the course down: the version that is on sale (or waiting for review) is rejected.</summary>
        public void RejectByComplaint(string adminNote)
        {
            if (string.IsNullOrWhiteSpace(adminNote))
                throw new DomainException("Admin note is required.");

            AdminNote = adminNote;

            var target = LiveVersion ?? WorkingVersion;
            if (target != null)
            {
                foreach (var chapter in ChaptersOf(target.CourseVersionID))
                {
                    chapter.NoteAsNonViolated();
                }
            }

            violatedPolicies.Clear();

            var now = DateTime.UtcNow;
            target?.Reject(now, adminNote);
            RejectedAt = now;
            SyncStatus();
        }

        public void MarkAsPublished(DateTime publishedAt)
        {
            var target = ReviewTarget
                ?? throw new DomainException("The course has no version to publish");

            PublishVersion(target, publishedAt, null);
            SyncStatus();
        }

        public void MarkAsRejected(DateTime rejectedAt, string note)
        {
            var target = ReviewTarget;
            target?.Reject(rejectedAt, note);
            AdminNote = note;
            RejectedAt = rejectedAt;
            SyncStatus();
        }

        /// <summary>Makes a version the one new students get; the version it replaces stays for those already learning from it.</summary>
        private void PublishVersion(CourseVersion version, DateTime at, string? adminNote)
        {
            var previous = LiveVersion;
            if (previous != null && previous != version)
                previous.Supersede();

            version.Publish(at, adminNote);
            PublishedAt = at;
        }

        /// <summary>The version an administrator reviews: the one waiting for it, otherwise the one on sale.</summary>
        private CourseVersion? ReviewTarget =>
            versions.Where(v => v.Status == CourseVersionStatus.InReview).OrderByDescending(v => v.Number).FirstOrDefault()
            ?? LiveVersion;

        /// <summary>
        /// <see cref="Status"/> is what the catalogue filters on: a course is on sale while one of its versions is published,
        /// otherwise it shows how its latest version stands.
        /// </summary>
        private void SyncStatus()
        {
            if (versions.Count == 0)
                return;

            if (LiveVersion != null)
            {
                Status = CourseStatus.Published;
                return;
            }

            // A draft is the teacher's own work and says nothing about the course: look at the latest version that was submitted
            var latest = versions.Where(v => v.Status != CourseVersionStatus.Draft).OrderByDescending(v => v.Number).FirstOrDefault();
            Status = latest?.Status == CourseVersionStatus.Rejected ? CourseStatus.Rejected : CourseStatus.InReview;
        }
        #endregion
    }
}

