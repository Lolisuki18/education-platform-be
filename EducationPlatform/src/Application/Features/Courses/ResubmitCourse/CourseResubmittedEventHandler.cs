using Application.Interface;
using Domain.CourseManagement.Events;
using Domain.IdentityManagement.Aggregate;
using Domain.IdentityManagement.Enum;
using Mediation;
using Domain.Common.Interfaces;

namespace Application.Features.Courses.ResubmitCourse
{
    public class CourseResubmittedEventHandler : INotificationHandler<CourseResubmittedEvent>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly INotificationService _notificationService;

        public CourseResubmittedEventHandler(IUnitOfWork unitOfWork, INotificationService notificationService)
        {
            _unitOfWork = unitOfWork;
            _notificationService = notificationService;
        }

        public async Task Handle(CourseResubmittedEvent notification, CancellationToken cancellationToken)
        {
            var adminIds = await _unitOfWork.GetRepository<IUserRepository>()
                .GetUserIdsByRoleAsync(Role.Admin, cancellationToken);

            foreach (var adminId in adminIds)
            {
                await _notificationService.SendAsync(
                    adminId.ToString(),
                    "Course submitted again",
                    $"The course \"{notification.Title}\" was rejected earlier and its teacher submitted it again for review.",
                    cancellationToken);
            }
        }
    }
}
