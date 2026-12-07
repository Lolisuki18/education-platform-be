using Domain.Common;
using System;

namespace Domain.CourseManagement.Events
{
    public class CourseResubmittedEvent : IDomainEvent
    {
        public Guid CourseId { get; }
        public string Title { get; }

        public CourseResubmittedEvent(Guid courseId, string title)
        {
            CourseId = courseId;
            Title = title;
        }
    }
}
