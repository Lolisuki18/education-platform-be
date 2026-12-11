using Domain.CourseManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;

namespace Domain.CourseManagement.Entity
{
    public class CourseReview
    {
        #region Attributes
        #endregion

        #region Properties
        public Guid Id { get; private set; }

        public Guid CourseID { get; private set; }

        public Guid StudentID { get; private set; }

        public float Rating { get; private set; }

        public string? Comment { get; private set; }

        public DateTime CreatedAt { get; private set; }

        public DateTime? UpdatedAt { get; private set; }

        public DateTime? DeleteAt { get; private set; }

        /// <summary>The teacher's public answer to this review (one per review).</summary>
        public string? TeacherReply { get; private set; }

        public DateTime? TeacherRepliedAt { get; private set; }

        public virtual Course Course { get; private set; } = null!;
        public virtual User Student { get; private set; } = null!;
        #endregion

        protected CourseReview() { }

        public CourseReview(Guid courseId, Guid studentId, float rating, string? comment)
        {
            Id = Guid.NewGuid();
            CourseID = courseId;
            StudentID = studentId;
            Rating = rating;
            Comment = comment;
            CreatedAt = DateTime.UtcNow;
        }
        #region Method
        public void UpdateReview(float rating, string? comment)
        {
            Rating = rating;
            Comment = string.IsNullOrWhiteSpace(comment) ? Comment : comment;
        }

        public const int MaxReplyLength = 1000;

        /// <summary>The teacher of the course answers the review (answering again replaces the earlier answer).</summary>
        public void ReplyAsTeacher(string reply, DateTime now)
        {
            if (DeleteAt != null)
                throw new Domain.Exceptions.DomainException("The review was deleted");
            if (string.IsNullOrWhiteSpace(reply))
                throw new Domain.Exceptions.DomainException("The reply cannot be empty");
            var trimmed = reply.Trim();
            if (trimmed.Length > MaxReplyLength)
                throw new Domain.Exceptions.DomainException($"The reply is too long (at most {MaxReplyLength} characters)");

            TeacherReply = trimmed;
            TeacherRepliedAt = now;
        }

        public void RemoveTeacherReply()
        {
            TeacherReply = null;
            TeacherRepliedAt = null;
        }

        public void DeleteReview()
        {
            DeleteAt = DateTime.UtcNow;
        }
        #endregion
    }
}
