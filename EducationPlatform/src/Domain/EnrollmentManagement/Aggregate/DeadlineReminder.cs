namespace Domain.EnrollmentManagement.Aggregate
{
    /// <summary>
    /// Remembers that a student was told an assignment is nearly due, so it is said once. Keyed by the original assignment:
    /// moving to a newer version of the course does not remind again.
    /// </summary>
    public class DeadlineReminder
    {
        public Guid EnrollmentID { get; private set; }
        public Guid AssignmentID { get; private set; }

        protected DeadlineReminder() { }

        public DeadlineReminder(Guid enrollmentId, Guid originalAssignmentId)
        {
            EnrollmentID = enrollmentId;
            AssignmentID = originalAssignmentId;
        }
    }
}
