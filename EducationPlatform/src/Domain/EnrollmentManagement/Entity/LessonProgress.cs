using Domain.CourseManagement.Entity;
using Domain.CourseManagement.ValueObject;
using Domain.Exceptions;

namespace Domain.EnrollmentManagement.Entity
{
    public class LessonProgress
    {
        #region Attributes
        private readonly List<QuizProgress> quizProgresses = new();
        #endregion

        #region Properties
        public Guid LessonProgressID { get; private set; }
        public bool IsCompleted { get; private set; }
        public DateTime? CompletedAt { get; private set; }

        /// <summary>Where the student stopped in the video, in seconds, to resume from.</summary>
        public int LastPositionSeconds { get; private set; }

        public Guid ChapterProgressID { get; private set; }
        public Guid LessonID { get; private set; }

        public IReadOnlyCollection<QuizProgress> QuizProgresses
        {
            get { return quizProgresses.AsReadOnly(); }
        }

        public Lesson Lesson { get; private set; } = null!;
        #endregion

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected LessonProgress() { }
#pragma warning restore CS8618

        public LessonProgress(
            Guid lessonProgressID,
            Guid chapterProgressID,
            Guid lessonID)
        {
            if (lessonProgressID == Guid.Empty)
                throw new DomainException(
                    "Lesson progress ID cannot be empty");

            if (chapterProgressID == Guid.Empty)
                throw new DomainException(
                    "Course progress ID cannot be empty");

            if (lessonID == Guid.Empty)
                throw new DomainException(
                    "Lesson ID cannot be empty");

            LessonProgressID = lessonProgressID;
            IsCompleted = false;
            ChapterProgressID = chapterProgressID;
            LessonID = lessonID;
        }

        #region Methods
        /// <summary>Follows the lesson into another version of the course. Results of quizzes it no longer has, or whose right answer changed, are dropped; a lesson that was finished through a changed quiz is open again.</summary>
        internal void MoveTo(Guid lessonId, ContentMap map)
        {
            LessonID = lessonId;
            var answerChanged = false;
            foreach (var quiz in quizProgresses.ToList())
            {
                if (map.Quizzes.TryGetValue(quiz.QuizID, out var newQuizId))
                {
                    quiz.MoveTo(newQuizId);
                }
                else
                {
                    quizProgresses.Remove(quiz);
                    answerChanged |= map.ChangedQuizzes.Contains(quiz.QuizID);
                }
            }

            // A lesson was finished by answering its quizzes: with one of them changed, it is not finished any more
            if (answerChanged)
            {
                IsCompleted = false;
                CompletedAt = null;
            }
        }

        public void WatchedUpTo(int seconds)
        {
            if (seconds < 0)
                throw new DomainException("Video position cannot be negative");

            LastPositionSeconds = seconds;
        }

        public void MarkCompleted()
        {
            IsCompleted = true;
            CompletedAt = DateTime.UtcNow;
        }

        /// <summary>
        /// A lesson with quizzes is completed by answering all of them correctly. A lesson without quizzes has nothing to
        /// check: it is completed only when the student marks it (<see cref="MarkCompleted"/>), never by itself.
        /// <paramref name="totalQuizzes"/> is the number of quizzes the lesson has, not the number attempted so far.
        /// </summary>
        public void RecalculateCompletion(int totalQuizzes)
        {
            if (IsCompleted) return;

            if (totalQuizzes > 0 && quizProgresses.Count(q => q.IsCorrect) >= totalQuizzes)
            {
                IsCompleted = true;
                CompletedAt = DateTime.UtcNow;
            }
        }

        /// <summary>Share of the lesson's quizzes answered correctly (0-100); a lesson without quizzes counts as 100.</summary>
        public decimal CalculateCorrectQuizRate(int totalQuizzes)
        {
            if (totalQuizzes <= 0)
                return 100m;

            var correct = Math.Min(quizProgresses.Count(q => q.IsCorrect), totalQuizzes);
            return Math.Round((decimal)correct * 100 / totalQuizzes, 2);
        }

        public QuizProgress AddQuizProgress(Guid quizId)
        {
            var quizProgress = new QuizProgress(Guid.NewGuid(), LessonProgressID, quizId);
            quizProgresses.Add(quizProgress);
            return quizProgress;
        }
        #endregion
    }
}

