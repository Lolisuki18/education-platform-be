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
        public void Update(string title, string? description)
        {
            if (string.IsNullOrWhiteSpace(title))
                throw new DomainException("Chapter title is required");

            Title = title.Trim();
            Description = description?.Trim();
        }

        internal void SetOrder(int order) => Order = order;

        public Lesson? FindLesson(Guid lessonId) => lessons.FirstOrDefault(l => l.LessonID == lessonId);

        /// <summary>Removes a lesson (with its quizzes, materials and assignments) and numbers the others again.</summary>
        public bool RemoveLesson(Guid lessonId)
        {
            var removed = lessons.RemoveAll(l => l.LessonID == lessonId) > 0;
            if (removed)
                Renumber();
            return removed;
        }

        /// <summary>Puts the lessons in the given order, which must name every lesson of the chapter exactly once.</summary>
        public void ReorderLessons(IReadOnlyList<Guid> orderedLessonIds)
        {
            if (orderedLessonIds.Count != lessons.Count || orderedLessonIds.Distinct().Count() != lessons.Count
                || lessons.Any(l => !orderedLessonIds.Contains(l.LessonID)))
                throw new DomainException("The new order must list every lesson of the chapter exactly once");

            for (var i = 0; i < orderedLessonIds.Count; i++)
            {
                lessons.First(l => l.LessonID == orderedLessonIds[i]).SetOrder(i + 1);
            }
            lessons.Sort((a, b) => a.Order.CompareTo(b.Order));
        }

        private void Renumber()
        {
            var ordered = lessons.OrderBy(l => l.Order).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                ordered[i].SetOrder(i + 1);
            }
        }

        /// <summary>A copy for a new version of the course, with all its lessons. Review notes are not carried over.</summary>
        internal Chapter CloneFor(Guid courseVersionId)
        {
            var copy = new Chapter(Guid.NewGuid(), Description, Title, Order, CourseID, courseVersionId) { SourceChapterID = SourceChapterID ?? ChapterID };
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

