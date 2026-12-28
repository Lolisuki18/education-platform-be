using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Enum;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Reminders
{
    public class SetStudyRemindersCommand : IRequest<Unit>
    {
        public bool Enabled { get; set; }
    }

    public class SetStudyRemindersCommandHandler : IRequestHandler<SetStudyRemindersCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public SetStudyRemindersCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<Unit> Handle(SetStudyRemindersCommand request, CancellationToken ct)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.UserID == _currentUser.Id, ct)
                ?? throw new AuthenticateException("User must be authenticated.");

            user.SetStudyReminders(request.Enabled);
            await _unitOfWork.CommitAsync(user.UserID.ToString());
            return Unit.Value;
        }
    }

    /// <summary>
    /// Reminds students who stopped in the middle of a course. One reminder per idle period: nothing more is sent until they
    /// study again. Returns how many were sent. Sent through notifications, so also by e-mail when e-mails are on.
    /// </summary>
    public class SendStudyRemindersCommand : IRequest<int>
    {
    }

    public class SendStudyRemindersCommandHandler : IRequestHandler<SendStudyRemindersCommand, int>
    {
        public const int IdleDays = 7;

        // Somebody idle for longer has moved on; it also keeps the first run from mailing every old enrollment
        public const int GiveUpDays = 30;
        private const int BatchSize = 200;

        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly INotificationService _notifications;

        public SendStudyRemindersCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, INotificationService notifications)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _notifications = notifications;
        }

        public async Task<int> Handle(SendStudyRemindersCommand request, CancellationToken ct)
        {
            var idleSince = DateTime.UtcNow.AddDays(-IdleDays);
            var giveUp = DateTime.UtcNow.AddDays(-GiveUpDays);

            var due = await _db.Enrollments
                .Where(e => e.CompletedAt == null
                    && (e.LastActivityAt ?? e.EnrolledAt) < idleSince
                    && (e.LastActivityAt ?? e.EnrolledAt) > giveUp
                    && (e.LastReminderAt == null || e.LastReminderAt < (e.LastActivityAt ?? e.EnrolledAt))
                    && e.Course.Status == CourseStatus.Published
                    && _db.Users.Any(u => u.UserID == e.StudentID && u.IsActive && u.IsVerified && u.DeletedAt == null && !u.StudyRemindersOff))
                .OrderBy(e => e.EnrolledAt)
                .Take(BatchSize)
                .ToListAsync(ct);
            if (due.Count == 0)
                return 0;

            var courseIds = due.Select(e => e.CourseID).Distinct().ToList();
            var titles = await _db.Courses.AsNoTracking()
                .Where(c => courseIds.Contains(c.CourseID))
                .ToDictionaryAsync(c => c.CourseID, c => c.Title, ct);

            foreach (var enrollment in due)
            {
                enrollment.RecordReminder();
                await _notifications.SendAsync(enrollment.StudentID.ToString(), "Your course is waiting",
                    $"You have not studied \"{titles[enrollment.CourseID]}\" for a while. Pick up where you left off. " +
                    "You can turn these reminders off in your settings.", ct);
            }

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync();
            return due.Count;
        }
    }
}
