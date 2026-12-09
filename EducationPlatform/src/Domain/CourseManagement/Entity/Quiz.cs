using Domain.CourseManagement.Enum;
using Domain.CourseManagement.ValueObject;
using Domain.Exceptions;

namespace Domain.CourseManagement.Entity
{
    public class Quiz
    {
        #region Attributes
        #endregion

        #region Properties
        public Guid QuizID { get; private set; }

        /// <summary>The quiz of the previous version this one was copied from, when it was copied.</summary>
        public Guid? SourceQuizID { get; private set; }
        public string Question { get; private set; }
        public string? Note { get; private set; }

        public Guid LessonID { get; private set; }

        public QuizAnswer Answer { get; private set; } = null!;
        #endregion

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected Quiz() { }
#pragma warning restore CS8618

        public Quiz(
            Guid quizId,
            string question,
            string? note,
            Guid lessonId)
        {
            if (quizId == Guid.Empty)
                throw new DomainException(
                    "Quiz ID cannot be empty");

            if (lessonId == Guid.Empty)
                throw new DomainException(
                    "Lesson ID cannot be empty");

            if (string.IsNullOrWhiteSpace(question))
                throw new DomainException(
                    "Question is required");

            QuizID = quizId;
            Question = question.Trim();
            Note = note?.Trim();
            LessonID = lessonId;
        }

        #region Methods
        public void Update(string question, string? note)
        {
            if (string.IsNullOrWhiteSpace(question))
                throw new DomainException("Question is required");

            Question = question.Trim();
            Note = note?.Trim();
        }

        /// <summary>A copy for the lesson of a new version; it remembers which quiz it was copied from.</summary>
        internal Quiz CloneFor(Guid lessonId)
        {
            var copy = new Quiz(Guid.NewGuid(), Question, Note, lessonId) { SourceQuizID = SourceQuizID ?? QuizID };
            copy.Answer = Answer.Copy();
            return copy;
        }

        public void AddAnswer(
            QuizType type,
            IEnumerable<string>? answers = null,
            IEnumerable<string>? options = null,
            bool? trueFalseValue = null)
        {
            // A true/false question is answered by its value alone: it has no list of answers and no options
            if (type == QuizType.TrueFalse)
            {
                Answer = QuizAnswer.TrueFalse(trueFalseValue ?? false);
                return;
            }

            if (answers == null || !answers.Any() || options == null || !options.Any())
                throw new DomainException(
                    "Quiz must have answer and options");

            Answer = type switch
            {
                QuizType.SingleChoice => QuizAnswer.SingleChoice(answers.First(), options),
                QuizType.MultipleChoice => QuizAnswer.MultipleChoice(answers, options),

                _ => throw new DomainException("Unsupported quiz type")
            };
        }
        #endregion
    }
}

