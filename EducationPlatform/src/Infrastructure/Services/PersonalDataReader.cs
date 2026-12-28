using Application.Interface;
using Application.Results;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Services
{
    /// <summary>
    /// Reads every record of one user with plain projections (no tracking, no domain objects), so the download
    /// stays cheap and cannot leak a field that was not chosen on purpose: password hashes, one-time codes and
    /// refresh-session hashes are never part of it.
    /// </summary>
    public class PersonalDataReader : IPersonalDataReader
    {
        private readonly EducationPlatformDBContext _db;

        public PersonalDataReader(EducationPlatformDBContext db)
        {
            _db = db;
        }

        public async Task<PersonalDataExport?> ReadAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;

            var profile = await _db.Users
                .AsNoTracking()
                .Where(u => u.UserID == userId)
                .Select(u => new ExportedProfile
                {
                    UserID = u.UserID,
                    Email = u.Email,
                    Phone = u.Phone,
                    Name = u.Name,
                    Bio = u.Bio,
                    Role = u.Role.ToString(),
                    IsVerified = u.IsVerified,
                    CreatedAt = u.CreatedAt,
                    ActiveSessions = u.RefreshSessions.Count(s => s.RevokedAt == null && s.ExpiresAt > now)
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (profile == null)
                return null;

            var enrollments = await _db.Enrollments
                .AsNoTracking()
                .Where(e => e.StudentID == userId)
                .OrderByDescending(e => e.EnrolledAt)
                .Select(e => new ExportedEnrollment
                {
                    CourseID = e.CourseID,
                    CourseTitle = e.Course.Title,
                    Status = e.Status.ToString(),
                    EnrolledAt = e.EnrolledAt,
                    CompletedAt = e.CompletedAt
                })
                .ToListAsync(cancellationToken);

            var orders = await _db.Orders
                .AsNoTracking()
                .Where(o => o.StudentID == userId)
                .OrderByDescending(o => o.CreatedAt)
                .Select(o => new ExportedOrder
                {
                    OrderCode = o.OrderCode,
                    CourseTitle = o.Course.Title,
                    TotalAmount = o.PlatformAmount + o.TeacherAmount,
                    Status = o.Status.ToString(),
                    CreatedAt = o.CreatedAt,
                    PaidAt = o.PaidAt
                })
                .ToListAsync(cancellationToken);

            var reviews = await _db.CourseReviews
                .AsNoTracking()
                .Where(r => r.StudentID == userId)
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new ExportedReview
                {
                    CourseTitle = r.Course.Title,
                    Rating = r.Rating,
                    Comment = r.Comment,
                    CreatedAt = r.CreatedAt
                })
                .ToListAsync(cancellationToken);

            var complaints = await _db.Complaints
                .AsNoTracking()
                .Where(c => c.StudentID == userId)
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => new ExportedComplaint
                {
                    CourseTitle = c.Course.Title,
                    Reason = c.Reason,
                    Status = c.Status.ToString(),
                    AdminNote = c.AdminNote,
                    CreatedAt = c.CreatedAt
                })
                .ToListAsync(cancellationToken);

            var notifications = await _db.Notifications
                .AsNoTracking()
                .Where(n => n.UserID == userId)
                .OrderByDescending(n => n.CreatedAt)
                .Select(n => new ExportedNotification
                {
                    Title = n.Title,
                    Message = n.Message,
                    CreatedAt = n.CreatedAt,
                    ReadAt = n.ReadAt
                })
                .ToListAsync(cancellationToken);

            var submissions = await _db.AssignmentSubmissions
                .AsNoTracking()
                .Where(s => s.StudentID == userId)
                .OrderByDescending(s => s.SubmittedAt)
                .Select(s => new ExportedAssignmentSubmission
                {
                    AttachmentName = s.AttachmentName,
                    AssignmentTitle = _db.Assignments.Where(a => a.AssignmentID == s.AssignmentID).Select(a => a.Title).FirstOrDefault() ?? string.Empty,
                    Content = s.Content,
                    SubmittedAt = s.SubmittedAt,
                    Score = s.Score,
                    Feedback = s.Feedback,
                    GradedAt = s.GradedAt
                })
                .ToListAsync(cancellationToken);

            var questions = await _db.LessonQuestions
                .AsNoTracking()
                .Where(q => q.StudentID == userId)
                .OrderByDescending(q => q.CreatedAt)
                .Select(q => new ExportedQuestion
                {
                    CourseTitle = _db.Courses.Where(x => x.CourseID == q.CourseID).Select(x => x.Title).FirstOrDefault() ?? string.Empty,
                    Body = q.Body,
                    CreatedAt = q.CreatedAt,
                    RepliesByYou = _db.QuestionAnswers.Where(a => a.QuestionID == q.QuestionID && a.AuthorID == userId).OrderBy(a => a.CreatedAt).Select(a => a.Body).ToList()
                })
                .ToListAsync(cancellationToken);

            var notes = await _db.LessonNotes
                .AsNoTracking()
                .Where(n => n.StudentID == userId)
                .OrderByDescending(n => n.CreatedAt)
                .Select(n => new ExportedNote
                {
                    CourseTitle = _db.Courses.Where(x => x.CourseID == n.CourseID).Select(x => x.Title).FirstOrDefault() ?? string.Empty,
                    Body = n.Body,
                    AtSecond = n.AtSecond,
                    CreatedAt = n.CreatedAt
                })
                .ToListAsync(cancellationToken);

            var certificates = await _db.Certificates
                .AsNoTracking()
                .Where(c => c.StudentID == userId)
                .OrderByDescending(c => c.IssuedAt)
                .Select(c => new ExportedCertificate
                {
                    Code = c.Code,
                    CourseTitle = _db.Courses.Where(x => x.CourseID == c.CourseID).Select(x => x.Title).FirstOrDefault() ?? string.Empty,
                    IssuedAt = c.IssuedAt
                })
                .ToListAsync(cancellationToken);

            var refunds = await _db.RefundRequests
                .AsNoTracking()
                .Where(r => r.StudentID == userId)
                .OrderByDescending(r => r.RequestedAt)
                .Select(r => new ExportedRefundRequest
                {
                    CourseTitle = r.Course.Title,
                    Amount = r.Amount,
                    Reason = r.Reason,
                    Status = r.Status.ToString(),
                    RequestedAt = r.RequestedAt,
                    ResolutionNote = r.ResolutionNote
                })
                .ToListAsync(cancellationToken);

            var coursesTaught = await _db.Courses
                .AsNoTracking()
                .Where(c => c.TeacherID == userId)
                .OrderBy(c => c.Title)
                .Select(c => new ExportedCourse
                {
                    CourseID = c.CourseID,
                    Title = c.Title,
                    Status = c.Status.ToString()
                })
                .ToListAsync(cancellationToken);

            return new PersonalDataExport
            {
                Profile = profile,
                Enrollments = enrollments,
                Orders = orders,
                Reviews = reviews,
                Complaints = complaints,
                Notifications = notifications,
                AssignmentSubmissions = submissions,
                Certificates = certificates,
                Questions = questions,
                Notes = notes,
                RefundRequests = refunds,
                CoursesTaught = coursesTaught
            };
        }
    }
}
