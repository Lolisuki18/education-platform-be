using Domain.Common;

namespace Domain.CourseManagement.Events
{
    /// <summary>A new version replaced the one on sale: students still learning from the old one can move to it.</summary>
    public class CourseNewVersionPublishedEvent : IDomainEvent
    {
        public Guid CourseID { get; }
        public string Title { get; }
        public Guid CourseVersionID { get; }
        public int VersionNumber { get; }

        /// <summary>The picture the course had before this version replaced it, when it did; it may be deleted if nothing else uses it.</summary>
        public string? ReplacedThumbnail { get; }

        public CourseNewVersionPublishedEvent(Guid courseId, string title, Guid courseVersionId, int versionNumber, string? replacedThumbnail = null)
        {
            CourseID = courseId;
            Title = title;
            CourseVersionID = courseVersionId;
            VersionNumber = versionNumber;
            ReplacedThumbnail = replacedThumbnail;
        }
    }
}
