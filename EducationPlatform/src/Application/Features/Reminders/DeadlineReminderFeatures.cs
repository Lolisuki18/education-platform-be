using System.Globalization;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Enum;
using Domain.EnrollmentManagement.Aggregate;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Reminders
{
    /// <summary>
    /// Tells students about assignments due within two days that they have not answered, once per assignment. Returns how
    /// many were sent. Students who turned study reminders off get none.
    /// </summary>
    public class SendDeadlineRemindersCommand : IRequest<int>
    {
    }

    public class SendDeadlineRemindersCommandHandler : IRequestHandler<SendDeadlineRemindersCommand, int>
    {
        // Wider than the day between two runs of the job, so no deadline falls between them
        public const int DaysAhead = 2;
        private const int BatchSize = 200;

        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly INotificationService _notifications;

        public SendDeadlineRemindersCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, INotificationService notifications)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _notifications = notifications;
        }

        public async Task<int> Handle(SendDeadlineRemindersCommand request, CancellationToken ct)
        {
            var now = DateTime.UtcNow;
            var horizon = now.AddDays(DaysAhead);

            var due = await (
                    from e in _db.Enrollments
                    from c in _db.Chapters.Where(c => c.CourseVersionID == e.CourseVersionID)
                    from l in c.Lessons
                    from a in l.Assignments
                    where a.DueDays != null
                        && e.EnrolledAt.AddDays((double)a.DueDays!) > now
                        && e.EnrolledAt.AddDays((double)a.DueDays!) <= horizon
                        && e.Course.Status == CourseStatus.Published
                        && !_db.AssignmentSubmissions.Any(s => s.EnrollmentID == e.EnrollmentID && s.AssignmentID == a.AssignmentID)
                        && !_db.DeadlineReminders.Any(r => r.EnrollmentID == e.EnrollmentID && r.AssignmentID == (a.SourceAssignmentID ?? a.AssignmentID))
                        && _db.Users.Any(u => u.UserID == e.StudentID && u.IsActive && u.IsVerified && u.DeletedAt == null && !u.StudyRemindersOff)
                    orderby e.EnrolledAt
                    select new
                    {
                        e.EnrollmentID,
                        e.StudentID,
                        e.EnrolledAt,
                        a.Title,
                        a.DueDays,
                        Original = a.SourceAssignmentID ?? a.AssignmentID,
                        CourseTitle = e.Course.Title
                    })
                .AsNoTracking()
                .Take(BatchSize)
                .ToListAsync(ct);
            if (due.Count == 0)
                return 0;

            foreach (var item in due)
            {
                _db.DeadlineReminders.Add(new DeadlineReminder(item.EnrollmentID, item.Original));
                var dueAt = item.EnrolledAt.AddDays(item.DueDays!.Value).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                await _notifications.SendAsync(item.StudentID.ToString(), "An assignment is due soon",
                    $"\"{item.Title}\" in \"{item.CourseTitle}\" is due on {dueAt} UTC. You can turn these reminders off in your settings.", ct);
            }

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync();
            return due.Count;
        }
    }
}
