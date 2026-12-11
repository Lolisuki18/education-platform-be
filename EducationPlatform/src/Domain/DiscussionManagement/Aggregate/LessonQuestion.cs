using Domain.Common.Interfaces;
using Domain.Exceptions;

namespace Domain.DiscussionManagement.Aggregate
{
    /// <summary>
    /// A question a student asks under a lesson. It is tied to the lesson as it is across versions of the course
    /// (<see cref="LessonKey"/> = the first lesson it was copied from), so students on different versions see the same
    /// conversation and nothing is lost when the teacher publishes a new version.
    /// </summary>
    public class LessonQuestion
    {
        public const int MaxBodyLength = 2_000;

        public Guid QuestionID { get; private set; }
        public Guid CourseID { get; private set; }
        public Guid LessonKey { get; private set; }
        public Guid StudentID { get; private set; }
        public string Body { get; private set; }
        public DateTime CreatedAt { get; private set; }

        /// <summary>Only the student who asked and the teacher can see a private question.</summary>
        public bool IsPrivate { get; private set; }

        /// <summary>Taken down (by the teacher or by the student); kept so the teacher can restore it. Null = visible.</summary>
        public DateTime? HiddenAt { get; private set; }

        /// <summary>The answer that solved it, chosen by the student or the teacher.</summary>
        public Guid? BestAnswerID { get; private set; }

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected LessonQuestion() { }
#pragma warning restore CS8618

        public LessonQuestion(Guid courseId, Guid lessonKey, Guid studentId, string body, DateTime? createdAt = null, bool isPrivate = false)
        {
            if (courseId == Guid.Empty || lessonKey == Guid.Empty || studentId == Guid.Empty)
                throw new DomainException("A question needs its course, lesson and student");

            QuestionID = Guid.NewGuid();
            CourseID = courseId;
            LessonKey = lessonKey;
            StudentID = studentId;
            Body = QuestionAnswer.ValidBody(body);
            CreatedAt = createdAt ?? DateTime.UtcNow;
            IsPrivate = isPrivate;
        }

        public bool IsHidden => HiddenAt != null;

        public void Hide(DateTime now) => HiddenAt ??= now;

        public void Restore() => HiddenAt = null;

        /// <summary>Marks an answer as the one that solved the question; pass null to clear it.</summary>
        public void SetBestAnswer(Guid? answerId) => BestAnswerID = answerId;

        /// <summary>A reply under this question, from the teacher or from the student who asked.</summary>
        public QuestionAnswer Reply(Guid authorId, bool fromTeacher, string body, DateTime? at = null)
        {
            if (IsHidden)
                throw new DomainException("This question was taken down");
            return new(QuestionID, authorId, fromTeacher, body, at);
        }
    }

    public class QuestionAnswer
    {
        public Guid AnswerID { get; private set; }
        public Guid QuestionID { get; private set; }
        public Guid AuthorID { get; private set; }
        public bool FromTeacher { get; private set; }
        public string Body { get; private set; }
        public DateTime CreatedAt { get; private set; }

#pragma warning disable CS8618
        protected QuestionAnswer() { }
#pragma warning restore CS8618

        internal QuestionAnswer(Guid questionId, Guid authorId, bool fromTeacher, string body, DateTime? createdAt)
        {
            if (questionId == Guid.Empty || authorId == Guid.Empty)
                throw new DomainException("A reply needs its question and author");

            AnswerID = Guid.NewGuid();
            QuestionID = questionId;
            AuthorID = authorId;
            FromTeacher = fromTeacher;
            Body = ValidBody(body);
            CreatedAt = createdAt ?? DateTime.UtcNow;
        }

        internal static string ValidBody(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
                throw new DomainException("The text cannot be empty");

            var trimmed = body.Trim();
            if (trimmed.Length > LessonQuestion.MaxBodyLength)
                throw new DomainException($"The text is too long (at most {LessonQuestion.MaxBodyLength} characters)");

            return trimmed;
        }
    }

    public interface ILessonQuestionRepository : IGenericRepository<LessonQuestion>
    {
        void AddAnswer(QuestionAnswer answer);

        /// <summary>Removes the questions the student asked and everything they wrote (used when their account is erased).</summary>
        Task DeleteAllForStudentAsync(Guid studentId, CancellationToken cancellationToken = default);
    }
}
