using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using FluentValidation;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Announcements
{
    /// <summary>The teacher tells every student of the course something (a new lesson, a change of plan).</summary>
    public class AnnounceToCourseCommand : IRequest<int>
    {
        public Guid CourseID { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    public class AnnounceToCourseCommandValidator : AbstractValidator<AnnounceToCourseCommand>
    {
        public AnnounceToCourseCommandValidator()
        {
            RuleFor(x => x.CourseID).NotEmpty();
            RuleFor(x => x.Title).NotEmpty().MaximumLength(100);
            RuleFor(x => x.Message).NotEmpty().MaximumLength(1000);
        }
    }

    /// <summary>Returns how many students were told. Delivery (in the app, and by e-mail when enabled) happens after the commit.</summary>
    public class AnnounceToCourseCommandHandler : IRequestHandler<AnnounceToCourseCommand, int>
    {
        /// <summary>One announcement per course in this time (whatever its title), so a teacher cannot flood their students.</summary>
        public static readonly TimeSpan MinimumGap = TimeSpan.FromMinutes(10);

        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;
        private readonly INotificationService _notificationService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly TimeProvider _time;

        public AnnounceToCourseCommandHandler(IApplicationDBContext db, ICurrentUser currentUser, INotificationService notificationService,
            IUnitOfWork unitOfWork, TimeProvider time)
        {
            _db = db;
            _currentUser = currentUser;
            _notificationService = notificationService;
            _unitOfWork = unitOfWork;
            _time = time;
        }

        public async Task<int> Handle(AnnounceToCourseCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var userId = _currentUser.Id.Value;

            var course = await _db.Courses.AsNoTracking().Where(c => c.CourseID == request.CourseID)
                .Select(c => new { c.TeacherID, c.Title }).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException($"Course with ID: {request.CourseID} is not found");
            if (course.TeacherID != userId)
                throw new ForbiddenException("Only the teacher of the course can make announcements to it");

            // Inside the transaction, so a failure further down gives the slot back
            await _unitOfWork.BeginTransactionAsync();

            // One statement decides: of two requests at the same moment only one gets through
            var now = _time.GetUtcNow().UtcDateTime;
            if (!await _unitOfWork.GetRepository<ICourseRepository>().TryRegisterAnnouncementAsync(request.CourseID, now, now - MinimumGap, ct))
                throw new ConflictException("This course was announced to a moment ago. Wait a few minutes before sending another announcement.");

            var courseName = course.Title.Length <= 70 ? course.Title : course.Title[..67] + "...";
            var title = $"[{courseName}] {request.Title.Trim()}";

            var students = await _db.Enrollments.AsNoTracking()
                .Where(e => e.CourseID == request.CourseID)
                .Select(e => e.StudentID).Distinct().ToListAsync(ct);

            // Stored and delivered in batches after the commit, not one round trip per student
            await _notificationService.SendManyAsync(students.Select(s => s.ToString()).ToList(), title, request.Message.Trim(), ct);

            await _unitOfWork.CommitAsync(userId.ToString());
            return students.Count;
        }
    }
}
