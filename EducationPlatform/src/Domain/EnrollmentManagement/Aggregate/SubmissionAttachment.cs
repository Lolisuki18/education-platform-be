namespace Domain.EnrollmentManagement.Aggregate
{
    /// <summary>
    /// The file of a submission, in its own table so lists of submissions do not load it. Kept in the database, not in media
    /// storage: it is private, and it goes away with its submission.
    /// </summary>
    public class SubmissionAttachment
    {
        public Guid SubmissionID { get; private set; }
        public byte[] Data { get; private set; } = Array.Empty<byte>();

        protected SubmissionAttachment() { }

        public SubmissionAttachment(Guid submissionId, byte[] data)
        {
            SubmissionID = submissionId;
            Data = data;
        }

        public void Replace(byte[] data) => Data = data;
    }
}
