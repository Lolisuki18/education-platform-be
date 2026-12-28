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

        /// <summary>When the teacher last announced something to the students of this course (limits how often they can).</summary>
        public DateTime? LastAnnouncementAt { get; private set; }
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

        #region Editing
        /// <summary>The version the teacher is changing: a draft, or one sent back before it went live. Never one under review.</summary>
        private CourseVersion EditableVersion()
        {
            var version = WorkingVersion
                ?? throw new DomainException("The course has no version open for editing; start a new version first");

            if (version.Status == CourseVersionStatus.InReview)
                throw new DomainException("The version is waiting for a review and cannot be changed");

            // Every change goes through here, so the revision moves with it
            version.Touch();
            return version;
        }

        private List<Chapter> EditableChapters() => ChaptersOf(EditableVersion().CourseVersionID).OrderBy(c => c.Order).ToList();

        private Chapter EditableChapter(Guid chapterId) =>
            EditableChapters().FirstOrDefault(c => c.ChapterID == chapterId)
            ?? throw new DomainException("The chapter does not belong to the version being edited");

        private Lesson EditableLesson(Guid lessonId) =>
            EditableChapters().Select(c => c.FindLesson(lessonId)).FirstOrDefault(l => l != null)
            ?? throw new DomainException("The lesson does not belong to the version being edited");

        /// <summary>
        /// Title, description and the other facts shown in the catalogue. While a version is on sale they are what its
        /// buyers saw, so they only change before the course is published.
        /// </summary>
        public void UpdateDetails(string title, string description, string thumbnailName, string prerequisites, string learningOutcomes, Guid gradeId, Guid subjectId)
        {
            var version = EditableVersion();

            if (string.IsNullOrWhiteSpace(title))
                throw new DomainException("Title is required");

            if (string.IsNullOrWhiteSpace(description))
                throw new DomainException("Description is required");

            if (gradeId == Guid.Empty || subjectId == Guid.Empty)
                throw new DomainException("Grade and subject are required");

            // While the course is on sale what its buyers saw stays: the change waits in the version and takes effect when it is approved
            if (LiveVersion != null)
            {
                version.SetPendingDetails(title.Trim(), description.Trim(), prerequisites?.Trim(), learningOutcomes?.Trim(), gradeId, subjectId);
                if (!string.IsNullOrWhiteSpace(thumbnailName))
                    version.SetPendingThumbnail(thumbnailName.Trim());
                return;
            }

            Title = title.Trim();
            Description = description.Trim();
            ThumbnailName = string.IsNullOrWhiteSpace(thumbnailName) ? ThumbnailName : thumbnailName;
            Prerequisites = prerequisites?.Trim();
            LearningOutcomes = learningOutcomes?.Trim();
            GradeID = gradeId;
            SubjectID = subjectId;
        }

        /// <summary>
        /// The teacher gives up the new version they were working on (a draft, or one that was sent back); the version on sale
        /// is not touched. A first version cannot be given up: the course would have nothing left.
        /// </summary>
        public void DiscardDraft()
        {
            var version = WorkingVersion
                ?? throw new DomainException("The course has no version being worked on");

            if (LiveVersion == null)
                throw new DomainException("The first version of a course cannot be discarded");

            if (version.Status == CourseVersionStatus.InReview)
                throw new DomainException("The version is waiting for a review and cannot be discarded");

            chapters.RemoveAll(c => c.CourseVersionID == version.CourseVersionID);
            versions.Remove(version);
            SyncStatus();
        }

        /// <summary>The picture of the course. While the course is on sale it waits in the version and is shown once the version is approved.</summary>
        public void ChangeThumbnail(string thumbnailName)
        {
            var version = EditableVersion();

            if (string.IsNullOrWhiteSpace(thumbnailName))
                throw new DomainException("Thumbnail is required");

            if (LiveVersion != null)
                version.SetPendingThumbnail(thumbnailName.Trim());
            else
                ThumbnailName = thumbnailName.Trim();
        }

        /// <summary>The price applies to new orders only, so it can change at any time.</summary>
        public void ChangePrice(decimal? price)
        {
            Price = price.HasValue ? CoursePrice.Paid(price.Value) : CoursePrice.Free();
        }

        public Chapter AppendChapter(string title, string? description)
        {
            var chapters = EditableChapters();
            return AddChapter(title, description ?? string.Empty, (chapters.Count == 0 ? 0 : chapters.Max(c => c.Order)) + 1);
        }

        public void ChangeChapter(Guid chapterId, string title, string? description) =>
            EditableChapter(chapterId).Update(title, description);

        public void DropChapter(Guid chapterId)
        {
            var chapter = EditableChapter(chapterId);
            chapters.Remove(chapter);

            var remaining = EditableChapters();
            for (var i = 0; i < remaining.Count; i++)
            {
                remaining[i].SetOrder(i + 1);
            }
        }

        /// <summary>Puts the chapters in the given order, which must name every chapter of the version exactly once.</summary>
        public void ReorderChapters(IReadOnlyList<Guid> orderedChapterIds)
        {
            var current = EditableChapters();
            if (orderedChapterIds.Count != current.Count || orderedChapterIds.Distinct().Count() != current.Count
                || current.Any(c => !orderedChapterIds.Contains(c.ChapterID)))
                throw new DomainException("The new order must list every chapter of the version exactly once");

            for (var i = 0; i < orderedChapterIds.Count; i++)
            {
                current.First(c => c.ChapterID == orderedChapterIds[i]).SetOrder(i + 1);
            }
        }

        public Lesson AppendLesson(Guid chapterId, string title, string objectives, string description, string videoUrl, bool isPreview = false)
        {
            var lesson = EditableChapter(chapterId).AddLesson(title, objectives, description, videoUrl);
            lesson.SetPreview(isPreview);
            return lesson;
        }

        /// <summary><paramref name="isPreview"/> null keeps what the lesson has.</summary>
        public void ChangeLesson(Guid lessonId, string title, string objectives, string description, string videoUrl, bool? isPreview = null)
        {
            var lesson = EditableLesson(lessonId);
            lesson.Update(title, objectives, description, videoUrl);
            lesson.SetPreview(isPreview ?? lesson.IsPreview);
        }

        public void DropLesson(Guid lessonId)
        {
            var chapter = EditableChapters().FirstOrDefault(c => c.FindLesson(lessonId) != null)
                ?? throw new DomainException("The lesson does not belong to the version being edited");
            chapter.RemoveLesson(lessonId);
        }

        public void ReorderLessons(Guid chapterId, IReadOnlyList<Guid> orderedLessonIds) =>
            EditableChapter(chapterId).ReorderLessons(orderedLessonIds);

        public Quiz AppendQuiz(Guid lessonId, string question, string? note, QuizType type, IEnumerable<string>? answers, IEnumerable<string>? options, bool? trueOrFalse)
        {
            var quiz = EditableLesson(lessonId).AddQuiz(question, note);
            quiz.AddAnswer(type, answers, options, trueOrFalse);
            return quiz;
        }

        public void ChangeQuiz(Guid quizId, string question, string? note, QuizType type, IEnumerable<string>? answers, IEnumerable<string>? options, bool? trueOrFalse)
        {
            var quiz = EditableChapters().SelectMany(c => c.Lessons).Select(l => l.FindQuiz(quizId)).FirstOrDefault(q => q != null)
                ?? throw new DomainException("The quiz does not belong to the version being edited");
            quiz.Update(question, note);
            quiz.AddAnswer(type, answers, options, trueOrFalse);
        }

        public void DropQuiz(Guid quizId)
        {
            var lesson = EditableChapters().SelectMany(c => c.Lessons).FirstOrDefault(l => l.FindQuiz(quizId) != null)
                ?? throw new DomainException("The quiz does not belong to the version being edited");
            lesson.RemoveQuiz(quizId);
        }

        public Material AppendMaterial(Guid lessonId, string name, string description, string url, MaterialType type) =>
            EditableLesson(lessonId).AddMaterial(name, description, url, type);

        public void ChangeMaterial(Guid materialId, string name, string description, string url, MaterialType type)
        {
            var material = EditableChapters().SelectMany(c => c.Lessons).Select(l => l.FindMaterial(materialId)).FirstOrDefault(m => m != null)
                ?? throw new DomainException("The material does not belong to the version being edited");
            material.Update(name, description, url, type);
        }

        public void DropMaterial(Guid materialId)
        {
            var lesson = EditableChapters().SelectMany(c => c.Lessons).FirstOrDefault(l => l.FindMaterial(materialId) != null)
                ?? throw new DomainException("The material does not belong to the version being edited");
            lesson.RemoveMaterial(materialId);
        }

        public Assignment AppendAssignment(Guid lessonId, string title, string description, int maxScore, int? dueDays = null) =>
            EditableLesson(lessonId).AddAssignment(title, description, maxScore, dueDays);

        public void ChangeAssignment(Guid assignmentId, string title, string description, int maxScore, int? dueDays = null)
        {
            var assignment = EditableChapters().SelectMany(c => c.Lessons).Select(l => l.FindAssignment(assignmentId)).FirstOrDefault(a => a != null)
                ?? throw new DomainException("The assignment does not belong to the version being edited");
            assignment.Update(title, description, maxScore);
            assignment.SetDueDays(dueDays);
        }

        public void DropAssignment(Guid assignmentId)
        {
            var lesson = EditableChapters().SelectMany(c => c.Lessons).FirstOrDefault(l => l.FindAssignment(assignmentId) != null)
                ?? throw new DomainException("The assignment does not belong to the version being edited");
            lesson.RemoveAssignment(assignmentId);
        }
        #endregion

        /// <summary>
        /// Starts a new version as a copy of the latest one that was published (or of the one asked for), for the teacher to change without touching
        /// what students are learning from. A course has at most one version being worked on.
        /// </summary>
        public CourseVersion StartDraft(Guid teacherId, Guid? basedOnVersionId = null)
        {
            if (teacherId != TeacherID)
                throw new DomainException("Only the teacher of the course can start a new version");

            if (WorkingVersion != null)
                throw new DomainException("The course already has a version being worked on");

            // By default the newest version that went live; the teacher may instead go back to an older one that still exists
            // (a replaced version is kept while students learn from it), for instance to undo a bad release
            var basis = basedOnVersionId.HasValue
                ? versions.FirstOrDefault(v => v.CourseVersionID == basedOnVersionId.Value && v.PublishedAt != null)
                    ?? throw new DomainException("That version does not exist any more, or was never published")
                : versions.Where(v => v.PublishedAt != null).OrderByDescending(v => v.Number).FirstOrDefault()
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
                target.MarkReviewed(now, approved: false);
                RejectedAt = now;
            }
            else
            {
                PublishVersion(target, now, adminNote);
                target.MarkReviewed(now, approved: true);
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

            // The changes to the details that were waiting in the version take effect now
            string? replacedThumbnail = null;
            if (version.HasPendingDetails)
            {
                Title = version.PendingTitle!;
                Description = version.PendingDescription!;
                Prerequisites = version.PendingPrerequisites;
                LearningOutcomes = version.PendingLearningOutcomes;
                GradeID = version.PendingGradeID!.Value;
                SubjectID = version.PendingSubjectID!.Value;
            }
            if (version.PendingThumbnailName != null)
            {
                if (ThumbnailName != version.PendingThumbnailName)
                    replacedThumbnail = ThumbnailName;
                ThumbnailName = version.PendingThumbnailName;
            }
            version.ClearPending();

            if (previous != null && previous != version)
                AddDomainEvent(new Events.CourseNewVersionPublishedEvent(CourseID, Title, version.CourseVersionID, version.Number, replacedThumbnail));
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

