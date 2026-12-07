using Domain.Common;
using System;

namespace Domain.CourseManagement.Events
{
    /// <summary>The teacher of a published course finished a new version and sent it to the administrators.</summary>
    public class CourseVersionSubmittedEvent : IDomainEvent
    {
        public Guid CourseId { get; }
        public string Title { get; }
        public int VersionNumber { get; }

        public CourseVersionSubmittedEvent(Guid courseId, string title, int versionNumber)
        {
            CourseId = courseId;
            Title = title;
            VersionNumber = versionNumber;
        }
    }
}
