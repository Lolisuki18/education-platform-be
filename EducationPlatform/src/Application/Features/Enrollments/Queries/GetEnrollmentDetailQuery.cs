using Application.Results;
using Mediation;
using Domain.Common.Interfaces;
using Application.Mapping;
using Application.Exceptions;
using Application.Common;
using Application.Interface;
using Domain.EnrollmentManagement.Aggregate;

namespace Application.Features.Enrollments.Queries.GetEnrollmentDetail
{
    public class GetEnrollmentDetailQuery : IRequest<EnrollmentDetailDTO>
    {
        public Guid EnrollmentID { get; set; }
    }

    public class GetEnrollmentDetailQueryHandler : IRequestHandler<GetEnrollmentDetailQuery, EnrollmentDetailDTO>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;
        private readonly ICurrentUser _currentUser;
        private readonly IMediaUrlSigner _mediaUrlSigner;

        public GetEnrollmentDetailQueryHandler(
            IUnitOfWork unitOfWork,
            IMapper mapper,
            ICurrentUser currentUser,
            IMediaUrlSigner mediaUrlSigner)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _currentUser = currentUser;
            _mediaUrlSigner = mediaUrlSigner;
        }

        public async Task<EnrollmentDetailDTO> Handle(GetEnrollmentDetailQuery request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var enrollment = await _unitOfWork
                .GetRepository<IEnrollmentRepository>()
                .GetEnrollmentDetailByID(request.EnrollmentID, cancellationToken);

            if (enrollment == null)
                throw new NotFoundException("Enrollment detail not found");

            // Basic authorization check
            if (enrollment.StudentID != _currentUser.Id.Value && _currentUser.Role != "Admin")
            {
                throw new ForbiddenException("You do not have permission to view this enrollment.");
            }

            var dto = _mapper.Map<EnrollmentDetailDTO>(enrollment);

            // The student learns from the version they enrolled on, not from whatever was published since
            if (dto.Course != null)
            {
                dto.Course.Chapters = dto.Course.Chapters.Where(c => c.CourseVersionID == enrollment.CourseVersionID).ToList();
                dto.Course.ViewingVersionID = enrollment.CourseVersionID;
            }

            var live = enrollment.Course?.LiveVersion;
            dto.NewerVersionAvailable = live != null && live.CourseVersionID != enrollment.CourseVersionID;

            // The answers must not travel to the student: they are in every copy of the course the DTO carries
            dto.HideCorrectAnswers();

            FillChapterCompletionRates(dto);

            // The caller owns this enrollment (or is an admin), so they may watch: hand out expiring video links
            return dto.ProtectVideos(_mediaUrlSigner);
        }

        /// <summary>Completed lessons over the lessons the chapter has (not only the ones the student started), 0-100.</summary>
        private static void FillChapterCompletionRates(EnrollmentDetailDTO dto)
        {
            var lessonsPerChapter = (dto.Course?.Chapters ?? new List<ChapterDTO>())
                .ToDictionary(c => c.ChapterID, c => c.Lessons?.Count ?? 0);

            foreach (var chapter in dto.CourseProgress?.ChapterProgresses ?? new List<ChapterProgressDTO>())
            {
                var total = lessonsPerChapter.GetValueOrDefault(chapter.ChapterID);
                var completed = chapter.LessonProgresses?.Count(l => l.IsCompleted) ?? 0;
                chapter.CompletionRate = total == 0 ? 0 : Math.Round((decimal)Math.Min(completed, total) * 100 / total, 2);
            }
        }
    }
}
