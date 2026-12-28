namespace Application.Results
{
    /// <summary>Everything the platform holds about one person (the "right of access" download).</summary>
    public class PersonalDataExport
    {
        public DateTime ExportedAt { get; set; }
        public ExportedProfile Profile { get; set; } = new();
        public List<ExportedEnrollment> Enrollments { get; set; } = new();
        public List<ExportedOrder> Orders { get; set; } = new();
        public List<ExportedReview> Reviews { get; set; } = new();
        public List<ExportedComplaint> Complaints { get; set; } = new();
        public List<ExportedNotification> Notifications { get; set; } = new();
        public List<ExportedAssignmentSubmission> AssignmentSubmissions { get; set; } = new();
        public List<ExportedCertificate> Certificates { get; set; } = new();
        public List<ExportedQuestion> Questions { get; set; } = new();
        public List<ExportedNote> Notes { get; set; } = new();
        public List<ExportedRefundRequest> RefundRequests { get; set; } = new();

        /// <summary>Courses the person teaches (empty for students).</summary>
        public List<ExportedCourse> CoursesTaught { get; set; } = new();
    }

    public class ExportedProfile
    {
        public Guid UserID { get; set; }
        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Bio { get; set; }
        public string Role { get; set; } = string.Empty;
        public bool IsVerified { get; set; }
        public DateTime CreatedAt { get; set; }
        public int ActiveSessions { get; set; }
    }

    public class ExportedEnrollment
    {
        public Guid CourseID { get; set; }
        public string CourseTitle { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime EnrolledAt { get; set; }
        public DateTime? CompletedAt { get; set; }
    }

    public class ExportedOrder
    {
        public long OrderCode { get; set; }
        public string CourseTitle { get; set; } = string.Empty;
        public decimal TotalAmount { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime? PaidAt { get; set; }
    }

    public class ExportedReview
    {
        public string CourseTitle { get; set; } = string.Empty;
        public float Rating { get; set; }
        public string? Comment { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class ExportedComplaint
    {
        public string CourseTitle { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string? AdminNote { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class ExportedNotification
    {
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime? ReadAt { get; set; }
    }

    public class ExportedAssignmentSubmission
    {
        public string? AttachmentName { get; set; }
        public string AssignmentTitle { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public DateTime SubmittedAt { get; set; }
        public int? Score { get; set; }
        public string? Feedback { get; set; }
        public DateTime? GradedAt { get; set; }
    }

    public class ExportedQuestion
    {
        public string CourseTitle { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public List<string> RepliesByYou { get; set; } = new();
    }

    public class ExportedNote
    {
        public string CourseTitle { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public int? AtSecond { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class ExportedCertificate
    {
        public string Code { get; set; } = string.Empty;
        public string CourseTitle { get; set; } = string.Empty;
        public DateTime IssuedAt { get; set; }
    }

    public class ExportedRefundRequest
    {
        public string CourseTitle { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime RequestedAt { get; set; }
        public string? ResolutionNote { get; set; }
    }

    public class ExportedCourse
    {
        public Guid CourseID { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }
}
