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

            // Logic to hide quiz answers from student view
            if (dto.CourseProgress?.ChapterProgresses != null)
            {
                foreach (var chapter in dto.CourseProgress.ChapterProgresses)
                {
                    if (chapter.LessonProgresses == null) continue;

                    foreach (var lesson in chapter.LessonProgresses)
                    {
                        if (lesson.QuizProgresses == null) continue;

                        foreach (var quizProgress in lesson.QuizProgresses)
                        {
                            if (quizProgress.Quiz?.Answer != null)
                            {
                                quizProgress.Quiz.Answer.CorrectAnswers = new List<string>();
                            }
                        }
                    }
                }
            }

            // The caller owns this enrollment (or is an admin), so they may watch: hand out expiring video links
            return dto.ProtectVideos(_mediaUrlSigner);
        }
    }
}
