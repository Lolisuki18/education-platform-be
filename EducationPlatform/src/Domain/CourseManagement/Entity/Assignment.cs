namespace Domain.CourseManagement.Entity
{
    public class Assignment
    {
        #region Attributes
        #endregion

        #region Properties
        public Guid AssignmentID { get; private set; }
        public string Title { get; private set; }
        public string Description { get; private set; }
        public int MaxScore { get; private set; }

        public Guid LessonID { get; private set; }

        /// <summary>
        /// Days a student has from enrolling to send the answer; null for no deadline. Counted from enrolment, not a calendar
        /// date: students join a course at any time.
        /// </summary>
        public int? DueDays { get; private set; }

        /// <summary>The first assignment this one was copied from (however many versions ago); null for an original.</summary>
        public Guid? SourceAssignmentID { get; private set; }
        #endregion

        // EF Core calls this constructor and then fills the properties
#pragma warning disable CS8618
        protected Assignment() { }
#pragma warning restore CS8618

        public const int MaxDueDays = 365;

        public static DateTime? DueAt(DateTime enrolledAt, int? dueDays) => dueDays.HasValue ? enrolledAt.AddDays(dueDays.Value) : null;

        internal void SetDueDays(int? days)
        {
            if (days is < 1 or > MaxDueDays)
                throw new Domain.Exceptions.DomainException($"The deadline must be 1 to {MaxDueDays} days after enrolling");

            DueDays = days;
        }

        internal void Update(string title, string description, int maxScore)
        {
            if (string.IsNullOrWhiteSpace(title))
                throw new Domain.Exceptions.DomainException("Assignment title is required");

            if (maxScore <= 0)
                throw new Domain.Exceptions.DomainException("Assignment max score must be greater than zero");

            Title = title.Trim();
            Description = description?.Trim() ?? string.Empty;
            MaxScore = maxScore;
        }

        internal Assignment CloneFor(Guid lessonId) =>
            new(Guid.NewGuid(), Title, Description, MaxScore, lessonId) { SourceAssignmentID = SourceAssignmentID ?? AssignmentID, DueDays = DueDays };

        public Assignment(
            Guid assignmentId,
            string title,
            string description,
            int maxScore,
            Guid lessonId)
        {
            AssignmentID = assignmentId;
            Title = title;
            Description = description;
            MaxScore = maxScore;
            LessonID = lessonId;
        }

        #region Methods
        #endregion
    }
}

