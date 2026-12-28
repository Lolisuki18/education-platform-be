using Application.Exceptions;
using Application.Interface;
using Application.Results;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Entity;
using Domain.EnrollmentManagement.Aggregate;
using FluentValidation;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Assignments
{
    /// <summary>A student's answer to an assignment as the student sees it.</summary>
    public class SubmissionDTO
    {
        public Guid SubmissionID { get; set; }
        public Guid AssignmentID { get; set; }
        public Guid EnrollmentID { get; set; }
        public string Content { get; set; } = string.Empty;
        public DateTime SubmittedAt { get; set; }

        /// <summary>Null when no file is attached.</summary>
        public string? AttachmentName { get; set; }
        public int MaxScore { get; set; }

        /// <summary>When the answer was due for this student; null for no deadline. A late answer is accepted and marked.</summary>
        public DateTime? DueAt { get; set; }
        public bool IsLate { get; set; }

        /// <summary>Null until the teacher has graded it.</summary>
        public int? Score { get; set; }
        public string? Feedback { get; set; }
        public DateTime? GradedAt { get; set; }
    }

    /// <summary>A submission in the teacher's list: who sent it, for which assignment.</summary>
    public class TeacherSubmissionDTO : SubmissionDTO
    {
        public Guid StudentID { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public string AssignmentTitle { get; set; } = string.Empty;
    }

    // ---------------------------------------------------------------- student sends an answer

    public class SubmitAssignmentCommand : IRequest<SubmissionDTO>
    {
        public Guid EnrollmentID { get; set; }
        public Guid AssignmentID { get; set; }
        public string Content { get; set; } = string.Empty;
    }

    public class SubmitAssignmentCommandValidator : AbstractValidator<SubmitAssignmentCommand>
    {
        public SubmitAssignmentCommandValidator()
        {
            RuleFor(x => x.EnrollmentID).NotEmpty();
            RuleFor(x => x.AssignmentID).NotEmpty();
            RuleFor(x => x.Content).NotEmpty().MaximumLength(AssignmentSubmission.MaxContentLength);
        }
    }

    public class SubmitAssignmentCommandHandler : IRequestHandler<SubmitAssignmentCommand, SubmissionDTO>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public SubmitAssignmentCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<SubmissionDTO> Handle(SubmitAssignmentCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var studentId = _currentUser.Id.Value;

            var (maxScore, dueAt) = await SubmissionAccess.CheckAsync(_db, request.EnrollmentID, request.AssignmentID, studentId, ct);

            var repository = _unitOfWork.GetRepository<IAssignmentSubmissionRepository>();
            var submission = await repository.FindAsync(request.EnrollmentID, request.AssignmentID, ct);
            if (submission == null)
            {
                submission = new AssignmentSubmission(Guid.NewGuid(), request.AssignmentID, request.EnrollmentID, studentId, request.Content);
                repository.Add(submission);
            }
            else
            {
                submission.Resubmit(request.Content);
            }

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(studentId.ToString());

            return SubmissionMapping.ToDto(submission, maxScore, dueAt);
        }
    }

    internal static class SubmissionAccess
    {
        /// <summary>The assignment's maximum score and deadline, once it is known that this student may answer it.</summary>
        public static async Task<(int MaxScore, DateTime? DueAt)> CheckAsync(IApplicationDBContext db, Guid enrollmentId, Guid assignmentId, Guid studentId, CancellationToken ct)
        {
            var enrollment = await db.Enrollments.AsNoTracking()
                .Where(e => e.EnrollmentID == enrollmentId)
                .Select(e => new { e.StudentID, e.CourseVersionID, e.EnrolledAt })
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Enrollment not found");
            if (enrollment.StudentID != studentId)
                throw new ForbiddenException("You are not the owner of this enrollment");

            // Only an assignment of the version the student is learning from can be answered
            var assignment = await db.Assignments.AsNoTracking()
                .Where(a => a.AssignmentID == assignmentId
                    && db.Chapters.Any(c => c.CourseVersionID == enrollment.CourseVersionID && c.Lessons.Any(l => l.LessonID == a.LessonID)))
                .Select(a => new { a.MaxScore, a.DueDays })
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Assignment not found in your course");
            return (assignment.MaxScore, Assignment.DueAt(enrollment.EnrolledAt, assignment.DueDays));
        }
    }

    // ---------------------------------------------------------------- student reads their own

    public class GetMySubmissionQuery : IRequest<SubmissionDTO>
    {
        public Guid EnrollmentID { get; set; }
        public Guid AssignmentID { get; set; }
    }

    public class GetMySubmissionQueryHandler : IRequestHandler<GetMySubmissionQuery, SubmissionDTO>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetMySubmissionQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<SubmissionDTO> Handle(GetMySubmissionQuery request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var row = await _db.AssignmentSubmissions.AsNoTracking()
                .Where(s => s.EnrollmentID == request.EnrollmentID && s.AssignmentID == request.AssignmentID && s.StudentID == _currentUser.Id.Value)
                .Select(s => new
                {
                    Submission = s,
                    Assignment = _db.Assignments.Where(a => a.AssignmentID == s.AssignmentID).Select(a => new { a.MaxScore, a.DueDays }).FirstOrDefault(),
                    EnrolledAt = _db.Enrollments.Where(e => e.EnrollmentID == s.EnrollmentID).Select(e => e.EnrolledAt).FirstOrDefault()
                })
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("You have not submitted this assignment yet");

            return SubmissionMapping.ToDto(row.Submission, row.Assignment?.MaxScore ?? 0, Assignment.DueAt(row.EnrolledAt, row.Assignment?.DueDays));
        }
    }

    // ---------------------------------------------------------------- teacher lists what was sent

    public class GetCourseSubmissionsQuery : IRequest<PagedResult<TeacherSubmissionDTO>>
    {
        public Guid CourseID { get; set; }

        /// <summary>Only the ones still waiting for a mark.</summary>
        public bool UngradedOnly { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class GetCourseSubmissionsQueryHandler : IRequestHandler<GetCourseSubmissionsQuery, PagedResult<TeacherSubmissionDTO>>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetCourseSubmissionsQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<PagedResult<TeacherSubmissionDTO>> Handle(GetCourseSubmissionsQuery request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            // A course of somebody else does not exist for this teacher
            if (!await _db.Courses.AsNoTracking().AnyAsync(c => c.CourseID == request.CourseID && c.TeacherID == _currentUser.Id.Value, ct))
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            var pageSize = Math.Clamp(request.PageSize, 1, 100);
            var pageIndex = Math.Max(1, request.PageIndex);

            // Students on older versions answer the assignments of their version: all of them belong to this course
            var query = _db.AssignmentSubmissions.AsNoTracking()
                .Where(s => _db.Enrollments.Any(e => e.EnrollmentID == s.EnrollmentID && e.CourseID == request.CourseID));
            if (request.UngradedOnly)
                query = query.Where(s => s.Score == null);

            var total = await query.CountAsync(ct);
            var rows = await query
                .OrderBy(s => s.Score != null).ThenBy(s => s.SubmittedAt)
                .Skip((pageIndex - 1) * pageSize).Take(pageSize)
                .Select(s => new
                {
                    Submission = s,
                    Assignment = _db.Assignments.Where(a => a.AssignmentID == s.AssignmentID).Select(a => new { a.Title, a.MaxScore, a.DueDays }).FirstOrDefault(),
                    EnrolledAt = _db.Enrollments.Where(e => e.EnrollmentID == s.EnrollmentID).Select(e => e.EnrolledAt).FirstOrDefault(),
                    StudentName = _db.Users.Where(u => u.UserID == s.StudentID).Select(u => u.Name).FirstOrDefault()
                })
                .ToListAsync(ct);

            return new PagedResult<TeacherSubmissionDTO>
            {
                PageIndex = pageIndex,
                PageSize = pageSize,
                TotalItems = total,
                Items = rows.Select(r =>
                {
                    var dto = new TeacherSubmissionDTO { StudentID = r.Submission.StudentID, StudentName = r.StudentName ?? string.Empty, AssignmentTitle = r.Assignment?.Title ?? string.Empty };
                    SubmissionMapping.Fill(dto, r.Submission, r.Assignment?.MaxScore ?? 0, Assignment.DueAt(r.EnrolledAt, r.Assignment?.DueDays));
                    return dto;
                }).ToList()
            };
        }
    }

    // ---------------------------------------------------------------- teacher grades

    public class GradeSubmissionCommand : IRequest<SubmissionDTO>
    {
        public Guid SubmissionID { get; set; }
        public int Score { get; set; }
        public string? Feedback { get; set; }
    }

    public class GradeSubmissionCommandValidator : AbstractValidator<GradeSubmissionCommand>
    {
        public GradeSubmissionCommandValidator()
        {
            RuleFor(x => x.SubmissionID).NotEmpty();
            RuleFor(x => x.Score).GreaterThanOrEqualTo(0);
            RuleFor(x => x.Feedback).MaximumLength(AssignmentSubmission.MaxFeedbackLength);
        }
    }

    public class GradeSubmissionCommandHandler : IRequestHandler<GradeSubmissionCommand, SubmissionDTO>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;
        private readonly INotificationService _notificationService;

        public GradeSubmissionCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser, INotificationService notificationService)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
            _notificationService = notificationService;
        }

        public async Task<SubmissionDTO> Handle(GradeSubmissionCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var teacherId = _currentUser.Id.Value;

            var submission = await _unitOfWork.GetRepository<IAssignmentSubmissionRepository>().GetByIdAsync(request.SubmissionID, ct)
                ?? throw new NotFoundException("Submission not found");

            // Only the teacher of the course; for anybody else the submission does not exist
            var enrolledAt = await _db.Enrollments.AsNoTracking()
                .Where(e => e.EnrollmentID == submission.EnrollmentID && _db.Courses.Any(c => c.CourseID == e.CourseID && c.TeacherID == teacherId))
                .Select(e => (DateTime?)e.EnrolledAt)
                .FirstOrDefaultAsync(ct);
            if (enrolledAt == null)
                throw new NotFoundException("Submission not found");

            var assignment = await _db.Assignments.AsNoTracking()
                .Where(a => a.AssignmentID == submission.AssignmentID)
                .Select(a => new { a.Title, a.MaxScore, a.DueDays })
                .FirstAsync(ct);

            submission.Grade(request.Score, assignment.MaxScore, request.Feedback, teacherId);

            // Delivery waits for the commit below, so the student is never told about a mark that was rolled back
            await _notificationService.SendAsync(
                submission.StudentID.ToString(),
                "Your assignment was graded",
                $"\"{assignment.Title}\": {submission.Score}/{assignment.MaxScore}.",
                ct);

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(teacherId.ToString());

            return SubmissionMapping.ToDto(submission, assignment.MaxScore, Assignment.DueAt(enrolledAt.Value, assignment.DueDays));
        }
    }

    internal static class SubmissionMapping
    {
        public static SubmissionDTO ToDto(AssignmentSubmission s, int maxScore, DateTime? dueAt)
        {
            var dto = new SubmissionDTO();
            Fill(dto, s, maxScore, dueAt);
            return dto;
        }

        public static void Fill(SubmissionDTO dto, AssignmentSubmission s, int maxScore, DateTime? dueAt)
        {
            dto.DueAt = dueAt;
            dto.IsLate = s.SubmittedAt > dueAt;
            dto.SubmissionID = s.SubmissionID;
            dto.AssignmentID = s.AssignmentID;
            dto.EnrollmentID = s.EnrollmentID;
            dto.Content = s.Content;
            dto.SubmittedAt = s.SubmittedAt;
            dto.AttachmentName = s.AttachmentName;
            dto.MaxScore = maxScore;
            dto.Score = s.Score;
            dto.Feedback = s.Feedback;
            dto.GradedAt = s.GradedAt;
        }
    }
}
