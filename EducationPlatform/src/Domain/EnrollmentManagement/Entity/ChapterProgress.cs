using Domain.CourseManagement.Entity;
using Domain.CourseManagement.ValueObject;
using Domain.Exceptions;

namespace Domain.EnrollmentManagement.Entity
{
    public class ChapterProgress
    {
        #region Attributes
        private readonly List<LessonProgress> lessonProgresses = new();
        #endregion

        #region Properties
        public Guid ChapterProgressID { get; private set; }
        public bool IsCompleted { get; private set; }

        public Guid CourseProgressID { get; private set; }
        public Guid ChapterID { get; private set; }

        public IReadOnlyCollection<LessonProgress> LessonProgresses
        {
            get { return lessonProgresses.AsReadOnly(); }
        }

        public Chapter Chapter { get; private set; } = null!;
        #endregion

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected ChapterProgress() { }
#pragma warning restore CS8618

        public ChapterProgress(Guid chapterProgressId, Guid courseProgressId, Guid chapterId)
        {
            if (chapterProgressId == Guid.Empty)
                throw new DomainException("Chapter progress ID cannot be empty");
            if (courseProgressId == Guid.Empty)
                throw new DomainException("Course progress ID cannot be empty");
            if (chapterId == Guid.Empty)
                throw new DomainException("Chapter ID cannot be empty");

            ChapterProgressID = chapterProgressId;
            CourseProgressID = courseProgressId;
            ChapterID = chapterId;
        }

        /// <summary>Follows the chapter into another version of the course; progress on lessons it no longer has is dropped.</summary>
        internal void MoveTo(Guid chapterId, ContentMap map)
        {
            ChapterID = chapterId;
            foreach (var lesson in lessonProgresses.ToList())
            {
                if (map.Lessons.TryGetValue(lesson.LessonID, out var newLessonId))
                    lesson.MoveTo(newLessonId, map);
                else
                    lessonProgresses.Remove(lesson);
            }
        }

        public LessonProgress AddLessonProgress(Guid lessonId)
        {
            var lessonProgress = new LessonProgress(Guid.NewGuid(), ChapterProgressID, lessonId);
            lessonProgresses.Add(lessonProgress);
            return lessonProgress;
        }

        /// <summary>Completed when every lesson the chapter has (not only the ones started) is completed.</summary>
        public void RecalculateCompletion(CourseStructure structure)
        {
            foreach (var lesson in lessonProgresses)
            {
                lesson.RecalculateCompletion(structure.QuizCount(ChapterID, lesson.LessonID));
            }

            var totalLessons = structure.LessonCount(ChapterID);
            IsCompleted = totalLessons > 0 && CompletedLessons(structure) == totalLessons;
        }

        /// <summary>Lessons of this chapter that are completed and still exist in the course.</summary>
        public int CompletedLessons(CourseStructure structure) =>
            lessonProgresses.Count(l => l.IsCompleted && structure.ContainsLesson(ChapterID, l.LessonID));
    }

}
