using Domain.Exceptions;

namespace Domain.CourseManagement.Entity
{
    public class Chapter
    {
        #region Attributes
        private readonly List<Lesson> lessons = new();
        #endregion

        #region Properties
        public Guid ChapterID { get; private set; }
        public string Title { get; private set; }
        public string? Description { get; private set; }
        public int Order { get; private set; }
        public bool IsViolated { get; private set; }
        public string? AdminNote { get; private set; }

        public Guid CourseID { get; private set; }

        /// <summary>The version of the course this chapter is part of.</summary>
        public Guid CourseVersionID { get; private set; }

        /// <summary>The chapter of the previous version this one was copied from, when it was copied.</summary>
        public Guid? SourceChapterID { get; private set; }

        public IReadOnlyCollection<Lesson> Lessons
        {
            get { return lessons.AsReadOnly(); }
        }
        #endregion

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected Chapter() { }
#pragma warning restore CS8618

        public Chapter(
            Guid chapterId,
            string? description,
            string title,
            int order,
            Guid courseId,
            Guid courseVersionId = default)
        {
            if (chapterId == Guid.Empty)
                throw new DomainException("Chapter ID cannot be empty");

            if (string.IsNullOrWhiteSpace(title))
                throw new DomainException("Chapter title is required");

            if (order <= 0)
                throw new DomainException("Chapter order must be greater than zero");

            ChapterID = chapterId;
            Title = title.Trim();
            Description = description?.Trim();
            Order = order;
            CourseID = courseId;
            CourseVersionID = courseVersionId;
        }

        #region Methods
        /// <summary>A copy for a new version of the course, with all its lessons. Review notes are not carried over.</summary>
        internal Chapter CloneFor(Guid courseVersionId)
        {
            var copy = new Chapter(Guid.NewGuid(), Description, Title, Order, CourseID, courseVersionId) { SourceChapterID = ChapterID };
            copy.lessons.AddRange(lessons.Select(l => l.CloneFor(copy.ChapterID)));
            return copy;
        }

        public Lesson AddLesson(
            string title,
            string objectives,
            string description,
            string videoUrl)
        {
            var lesson = new Lesson(
                Guid.NewGuid(),
                title,
                objectives,
                description,
                videoUrl,
                lessons.Count + 1,
                ChapterID);

            lessons.Add(lesson);

            return lesson;
        }

        public void NoteAsViolated(string adminNote)
        {
            if (string.IsNullOrEmpty(adminNote))
                throw new DomainException($"All violated lesson must contain a note");

            IsViolated = true;
            AdminNote = adminNote.Trim();
        }

        public void NoteAsNonViolated()
        {
            IsViolated = false;
            AdminNote = string.Empty;
        }
        #endregion
    }
}

