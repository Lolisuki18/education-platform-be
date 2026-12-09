using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Events;
using Domain.EnrollmentManagement.Aggregate;
using Mediation;

namespace Application.Features.Courses.Drafts
{
    /// <summary>
    /// Tells the students who are in the middle of the course that a newer version exists. Students who have not started are
    /// moved over silently (see CourseVersionCleanupService), so they get no message.
    /// </summary>
    public class CourseNewVersionPublishedEventHandler : INotificationHandler<CourseNewVersionPublishedEvent>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly INotificationService _notificationService;

        public CourseNewVersionPublishedEventHandler(IUnitOfWork unitOfWork, INotificationService notificationService)
        {
            _unitOfWork = unitOfWork;
            _notificationService = notificationService;
        }

        public async Task Handle(CourseNewVersionPublishedEvent notification, CancellationToken cancellationToken)
        {
            var studentIds = await _unitOfWork.GetRepository<IEnrollmentRepository>()
                .GetStudentsStillOnOlderVersion(notification.CourseID, notification.CourseVersionID, cancellationToken);

            foreach (var studentId in studentIds)
            {
                await _notificationService.SendAsync(
                    studentId.ToString(),
                    "A new version of your course is available",
                    $"The course \"{notification.Title}\" has a new version. You can keep learning from yours, or move to the new one and keep the progress on what did not change.",
                    cancellationToken);
            }
        }
    }
}
