using Domain.CourseManagement.ValueObject;
using Domain.Exceptions;

namespace Domain.EnrollmentManagement.Entity
{
    public class CourseProgress
    {
        #region Attributes
        private readonly List<ChapterProgress> chapterProgresses = new();
        #endregion

        #region Properties
        public Guid CourseProgressID { get; private set; }
        public decimal CompletionRate { get; private set; }
        public bool IsCompleted { get; private set; }

        public Guid EnrollmentID { get; private set; }

        public IReadOnlyCollection<ChapterProgress> ChapterProgresses => chapterProgresses.AsReadOnly();
        #endregion

        protected CourseProgress() { }

        public CourseProgress(Guid courseProgressId, Guid enrollmentId)
        {
            if (courseProgressId == Guid.Empty)
                throw new DomainException("Course progress ID cannot be empty");

            if (enrollmentId == Guid.Empty)
                throw new DomainException("Enrollment ID cannot be empty");

            CourseProgressID = courseProgressId;
            CompletionRate = 0;
            IsCompleted = false;
            EnrollmentID = enrollmentId;
        }

        #region Methods
        /// <summary>Carries the progress over to another version: what it has no counterpart for is dropped.</summary>
        internal void MoveTo(ContentMap map)
        {
            foreach (var chapter in chapterProgresses.ToList())
            {
                if (map.Chapters.TryGetValue(chapter.ChapterID, out var newChapterId))
                    chapter.MoveTo(newChapterId, map);
                else
                    chapterProgresses.Remove(chapter);
            }
        }

        public ChapterProgress AddChapterProgress(Guid chapterId)
        {
            var chapterProgress = new ChapterProgress(Guid.NewGuid(), CourseProgressID, chapterId);
            chapterProgresses.Add(chapterProgress);
            return chapterProgress;
        }

        /// <summary>
        /// The rate is completed lessons over the lessons the course has now. Progress of a chapter or lesson that was
        /// removed from the course does not count.
        /// </summary>
        public void RecalculateCompletion(CourseStructure structure)
        {
            foreach (var chapter in chapterProgresses.Where(c => structure.ContainsChapter(c.ChapterID)))
            {
                chapter.RecalculateCompletion(structure);
            }

            var totalLessons = structure.TotalLessons;
            if (totalLessons == 0)
            {
                CompletionRate = 0;
                IsCompleted = false;
                return;
            }

            var completedLessons = chapterProgresses.Sum(c => c.CompletedLessons(structure));

            CompletionRate = Math.Round((decimal)completedLessons * 100 / totalLessons, 2);
            IsCompleted = completedLessons >= totalLessons;
        }
        #endregion
    }
}

