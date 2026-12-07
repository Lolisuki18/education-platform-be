using Application.Interface;
using Domain.CourseManagement.Events;
using Domain.Common.Interfaces;
using Domain.IdentityManagement.Aggregate;
using Domain.IdentityManagement.Enum;
using Mediation;

namespace Application.Features.Courses.Drafts
{
    public class CourseVersionSubmittedEventHandler : INotificationHandler<CourseVersionSubmittedEvent>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly INotificationService _notificationService;

        public CourseVersionSubmittedEventHandler(IUnitOfWork unitOfWork, INotificationService notificationService)
        {
            _unitOfWork = unitOfWork;
            _notificationService = notificationService;
        }

        public async Task Handle(CourseVersionSubmittedEvent notification, CancellationToken cancellationToken)
        {
            var adminIds = await _unitOfWork.GetRepository<IUserRepository>()
                .GetUserIdsByRoleAsync(Role.Admin, cancellationToken);

            foreach (var adminId in adminIds)
            {
                await _notificationService.SendAsync(
                    adminId.ToString(),
                    "New version waiting for review",
                    $"Version {notification.VersionNumber} of the course \"{notification.Title}\" was submitted and needs to be reviewed.",
                    cancellationToken);
            }
        }
    }
}
