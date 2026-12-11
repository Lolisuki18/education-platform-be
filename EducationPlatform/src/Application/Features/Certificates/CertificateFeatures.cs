using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.EnrollmentManagement.Aggregate;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Certificates
{
    /// <summary>A certificate as its holder sees it.</summary>
    public class CertificateDTO
    {
        public string Code { get; set; } = string.Empty;
        public Guid EnrollmentID { get; set; }
        public Guid CourseID { get; set; }
        public string CourseTitle { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public DateTime IssuedAt { get; set; }
    }

    /// <summary>What a third party learns when they check a code: who finished which course, and when. Nothing else.</summary>
    public class CertificateVerificationDTO
    {
        public bool Valid { get; set; }
        public string Code { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string CourseTitle { get; set; } = string.Empty;
        public string TeacherName { get; set; } = string.Empty;
        public DateTime IssuedAt { get; set; }
    }

    // ---------------------------------------------------------------- the student asks for it

    public class IssueCertificateCommand : IRequest<CertificateDTO>
    {
        public Guid EnrollmentID { get; set; }
    }

    public class IssueCertificateCommandHandler : IRequestHandler<IssueCertificateCommand, CertificateDTO>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public IssueCertificateCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<CertificateDTO> Handle(IssueCertificateCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var enrollment = await _db.Enrollments.AsNoTracking()
                .Where(e => e.EnrollmentID == request.EnrollmentID)
                .Select(e => new { e.StudentID, e.CourseID, e.CourseVersionID, Completed = e.CourseProgress.IsCompleted })
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Enrollment not found");
            if (enrollment.StudentID != _currentUser.Id.Value)
                throw new ForbiddenException("You are not the owner of this enrollment");

            var repository = _unitOfWork.GetRepository<ICertificateRepository>();
            var certificate = await repository.FindByEnrollmentAsync(request.EnrollmentID, ct);

            // Asking again returns the same certificate, even if the course has grown since
            if (certificate == null)
            {
                if (!enrollment.Completed)
                    throw new BadRequestException("Finish the whole course to get the certificate.");

                // A refund that waits for the administrator freezes the course: finishing it now must not outrun the decision
                if (await _db.RefundRequests.AsNoTracking().AnyAsync(r => r.StudentID == enrollment.StudentID && r.CourseID == enrollment.CourseID
                        && r.Status == Domain.OrderManagement.Enum.RefundStatus.Pending, ct))
                    throw new BadRequestException("A refund request for this course is waiting for a decision; the certificate cannot be issued meanwhile.");

                // Every assignment of the version the student learns from must have been answered (marked or not)
                var unanswered = await _db.Assignments.AsNoTracking()
                    .CountAsync(a => _db.Chapters.Any(c => c.CourseVersionID == enrollment.CourseVersionID && c.Lessons.Any(l => l.LessonID == a.LessonID))
                        && !_db.AssignmentSubmissions.Any(s => s.EnrollmentID == request.EnrollmentID && s.AssignmentID == a.AssignmentID), ct);
                if (unanswered > 0)
                    throw new BadRequestException($"Send your answer to the {unanswered} assignment(s) you have not done yet to get the certificate.");

                certificate = new Certificate(Guid.NewGuid(), request.EnrollmentID, enrollment.StudentID, enrollment.CourseID);
                repository.Add(certificate);
                await _unitOfWork.BeginTransactionAsync();
                await _unitOfWork.CommitAsync(_currentUser.Id.Value.ToString());
            }

            return await CertificateReader.ForHolderAsync(_db, certificate, ct);
        }
    }

    public class GetMyCertificateQuery : IRequest<CertificateDTO>
    {
        public Guid EnrollmentID { get; set; }
    }

    public class GetMyCertificateQueryHandler : IRequestHandler<GetMyCertificateQuery, CertificateDTO>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetMyCertificateQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<CertificateDTO> Handle(GetMyCertificateQuery request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var certificate = await _db.Certificates.AsNoTracking()
                .FirstOrDefaultAsync(c => c.EnrollmentID == request.EnrollmentID && c.StudentID == _currentUser.Id.Value, ct)
                ?? throw new NotFoundException("No certificate has been issued for this enrollment yet");

            return await CertificateReader.ForHolderAsync(_db, certificate, ct);
        }
    }

    // ---------------------------------------------------------------- anybody checks a code

    public class VerifyCertificateQuery : IRequest<CertificateVerificationDTO>
    {
        public string Code { get; set; } = string.Empty;
    }

    public class VerifyCertificateQueryHandler : IRequestHandler<VerifyCertificateQuery, CertificateVerificationDTO>
    {
        private readonly IApplicationDBContext _db;

        public VerifyCertificateQueryHandler(IApplicationDBContext db)
        {
            _db = db;
        }

        public async Task<CertificateVerificationDTO> Handle(VerifyCertificateQuery request, CancellationToken ct)
        {
            var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();

            var row = await _db.Certificates.AsNoTracking()
                .Where(c => c.Code == code)
                .Select(c => new
                {
                    c.Code,
                    c.IssuedAt,
                    Student = _db.Users.Where(u => u.UserID == c.StudentID).Select(u => u.Name).FirstOrDefault(),
                    Course = _db.Courses.Where(x => x.CourseID == c.CourseID).Select(x => new { x.Title, Teacher = x.Teacher.Name }).FirstOrDefault()
                })
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("No certificate has this code");

            return new CertificateVerificationDTO
            {
                Valid = true,
                Code = row.Code,
                StudentName = row.Student ?? string.Empty,
                CourseTitle = row.Course?.Title ?? string.Empty,
                TeacherName = row.Course?.Teacher ?? string.Empty,
                IssuedAt = row.IssuedAt
            };
        }
    }

    internal static class CertificateReader
    {
        public static async Task<CertificateDTO> ForHolderAsync(IApplicationDBContext db, Certificate certificate, CancellationToken ct)
        {
            var names = await db.Courses.AsNoTracking()
                .Where(c => c.CourseID == certificate.CourseID)
                .Select(c => new
                {
                    c.Title,
                    Student = db.Users.Where(u => u.UserID == certificate.StudentID).Select(u => u.Name).FirstOrDefault()
                })
                .FirstOrDefaultAsync(ct);

            return new CertificateDTO
            {
                Code = certificate.Code,
                EnrollmentID = certificate.EnrollmentID,
                CourseID = certificate.CourseID,
                CourseTitle = names?.Title ?? string.Empty,
                StudentName = names?.Student ?? string.Empty,
                IssuedAt = certificate.IssuedAt
            };
        }
    }
}
