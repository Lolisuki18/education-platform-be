using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.EnrollmentManagement.Aggregate;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Assignments
{
    public sealed record SubmissionFile(string Name, string ContentType, byte[] Data);

    /// <summary>Which files a submission may carry, told by their first bytes, not by what the client calls them.</summary>
    public static class SubmissionFileType
    {
        private static readonly (byte[] Magic, string Extension, string ContentType)[] Allowed =
        {
            ("%PDF-"u8.ToArray(), ".pdf", "application/pdf"),
            (new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, ".png", "image/png"),
            (new byte[] { 0xFF, 0xD8, 0xFF }, ".jpg", "image/jpeg")
        };

        public static (string Extension, string ContentType)? Detect(byte[] data)
        {
            foreach (var type in Allowed)
                if (data.AsSpan().StartsWith(type.Magic))
                    return (type.Extension, type.ContentType);
            return null;
        }

        /// <summary>The client's name without folders or control characters, with the extension the content really has.</summary>
        public static string SafeName(string? name, string extension)
        {
            var stem = Path.GetFileNameWithoutExtension((name ?? string.Empty).Replace('\\', '/').Split('/')[^1]);
            stem = new string(stem.Where(c => !char.IsControl(c)).ToArray()).Trim();
            var max = AssignmentSubmission.MaxAttachmentNameLength - extension.Length;
            return (stem.Length == 0 ? "file" : stem.Length > max ? stem[..max] : stem) + extension;
        }
    }

    public class AttachSubmissionFileCommand : IRequest<SubmissionDTO>
    {
        public Guid EnrollmentID { get; set; }
        public Guid AssignmentID { get; set; }
        public string FileName { get; set; } = string.Empty;
        public byte[] Data { get; set; } = Array.Empty<byte>();
    }

    public class AttachSubmissionFileCommandHandler : IRequestHandler<AttachSubmissionFileCommand, SubmissionDTO>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;
        private readonly IVirusScanner _scanner;

        public AttachSubmissionFileCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser, IVirusScanner scanner)
        {
            _scanner = scanner;
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<SubmissionDTO> Handle(AttachSubmissionFileCommand request, CancellationToken ct)
        {
            var studentId = _currentUser.Id ?? throw new AuthenticateException("User must be authenticated.");

            if (request.Data.Length > AssignmentSubmission.MaxAttachmentBytes)
                throw new BadRequestException($"The file can be at most {AssignmentSubmission.MaxAttachmentBytes / 1024 / 1024} MB.");
            var type = SubmissionFileType.Detect(request.Data)
                ?? throw new BadRequestException("Only PDF, PNG and JPEG files can be attached.");

            var (maxScore, dueAt) = await SubmissionAccess.CheckAsync(_db, request.EnrollmentID, request.AssignmentID, studentId, ct);
            if (!await _scanner.IsCleanAsync(request.Data, ct))
                throw new BadRequestException("The file was rejected by the virus scanner.");

            var repository = _unitOfWork.GetRepository<IAssignmentSubmissionRepository>();
            var submission = await repository.FindAsync(request.EnrollmentID, request.AssignmentID, ct);
            if (submission == null)
            {
                submission = AssignmentSubmission.ForFile(request.AssignmentID, request.EnrollmentID, studentId);
                repository.Add(submission);
            }

            submission.Attach(SubmissionFileType.SafeName(request.FileName, type.Extension));
            await repository.SaveAttachmentAsync(submission.SubmissionID, request.Data, ct);

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(studentId.ToString());

            return SubmissionMapping.ToDto(submission, maxScore, dueAt);
        }
    }

    public class GetSubmissionFileQuery : IRequest<SubmissionFile>
    {
        public Guid SubmissionID { get; set; }
    }

    public class GetSubmissionFileQueryHandler : IRequestHandler<GetSubmissionFileQuery, SubmissionFile>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetSubmissionFileQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<SubmissionFile> Handle(GetSubmissionFileQuery request, CancellationToken ct)
        {
            var userId = _currentUser.Id ?? throw new AuthenticateException("User must be authenticated.");

            // The student who sent it and the teacher of the course; for anybody else it does not exist
            var row = await _db.AssignmentSubmissions.AsNoTracking()
                .Where(s => s.SubmissionID == request.SubmissionID && s.AttachmentName != null
                    && (s.StudentID == userId || _db.Enrollments.Any(e => e.EnrollmentID == s.EnrollmentID
                        && _db.Courses.Any(c => c.CourseID == e.CourseID && c.TeacherID == userId))))
                .Select(s => new
                {
                    s.AttachmentName,
                    Data = _db.SubmissionAttachments.Where(a => a.SubmissionID == s.SubmissionID).Select(a => a.Data).FirstOrDefault()
                })
                .FirstOrDefaultAsync(ct);
            if (row?.Data == null)
                throw new NotFoundException("Attachment not found");

            var type = SubmissionFileType.Detect(row.Data);
            return new SubmissionFile(row.AttachmentName!, type?.ContentType ?? "application/octet-stream", row.Data);
        }
    }
}
