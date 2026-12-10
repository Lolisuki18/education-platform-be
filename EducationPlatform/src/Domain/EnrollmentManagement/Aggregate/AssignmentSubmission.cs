using Domain.Exceptions;

namespace Domain.EnrollmentManagement.Aggregate
{
    /// <summary>
    /// A student's answer to one assignment, and the teacher's mark for it. A student has one submission per assignment:
    /// sending again replaces it until the teacher has graded it.
    /// </summary>
    public class AssignmentSubmission
    {
        public const int MaxContentLength = 10_000;
        public const int MaxFeedbackLength = 2_000;

        public Guid SubmissionID { get; private set; }
        public Guid AssignmentID { get; private set; }
        public Guid EnrollmentID { get; private set; }
        public Guid StudentID { get; private set; }

        public string Content { get; private set; }
        public DateTime SubmittedAt { get; private set; }

        public int? Score { get; private set; }
        public string? Feedback { get; private set; }
        public DateTime? GradedAt { get; private set; }
        public Guid? GradedBy { get; private set; }

        public bool IsGraded => Score.HasValue;

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected AssignmentSubmission() { }
#pragma warning restore CS8618

        public AssignmentSubmission(Guid submissionId, Guid assignmentId, Guid enrollmentId, Guid studentId, string content, DateTime? submittedAt = null)
        {
            if (assignmentId == Guid.Empty || enrollmentId == Guid.Empty || studentId == Guid.Empty)
                throw new DomainException("A submission needs an assignment, an enrollment and a student");

            SubmissionID = submissionId;
            AssignmentID = assignmentId;
            EnrollmentID = enrollmentId;
            StudentID = studentId;
            Content = ValidContent(content);
            SubmittedAt = submittedAt ?? DateTime.UtcNow;
        }

        /// <summary>The student moved to a newer version of the course: the answer follows to the same assignment there.</summary>
        public void MoveToAssignment(Guid assignmentId)
        {
            if (assignmentId == Guid.Empty)
                throw new DomainException("An assignment is required");

            AssignmentID = assignmentId;
        }

        /// <summary>The student sends a new answer in place of the old one. Once the teacher has graded it, it is final.</summary>
        public void Resubmit(string content, DateTime? at = null)
        {
            if (IsGraded)
                throw new DomainException("This assignment has been graded and can no longer be changed");

            Content = ValidContent(content);
            SubmittedAt = at ?? DateTime.UtcNow;
        }

        /// <summary>The teacher marks the answer. It can be corrected later by grading again.</summary>
        public void Grade(int score, int maxScore, string? feedback, Guid teacherId, DateTime? at = null)
        {
            if (score < 0 || score > maxScore)
                throw new DomainException($"The score must be between 0 and {maxScore}");

            var trimmed = feedback?.Trim();
            if (trimmed != null && trimmed.Length > MaxFeedbackLength)
                throw new DomainException($"The feedback is too long (at most {MaxFeedbackLength} characters)");

            Score = score;
            Feedback = string.IsNullOrEmpty(trimmed) ? null : trimmed;
            GradedBy = teacherId;
            GradedAt = at ?? DateTime.UtcNow;
        }

        private static string ValidContent(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
                throw new DomainException("The answer cannot be empty");

            var trimmed = content.Trim();
            if (trimmed.Length > MaxContentLength)
                throw new DomainException($"The answer is too long (at most {MaxContentLength} characters)");

            return trimmed;
        }
    }
}
