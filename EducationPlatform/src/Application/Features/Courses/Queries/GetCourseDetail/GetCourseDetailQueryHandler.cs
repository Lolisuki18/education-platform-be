using Application.Common;
using Application.Exceptions;
using Application.Results;
using Application.Mapping;
using Domain.CourseManagement.Enum;
using Domain.IdentityManagement.Enum;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Mediation;
using Application.Interface;

namespace Application.Features.Courses.Queries.GetCourseDetail
{
    public class GetCourseDetailQueryHandler : IRequestHandler<GetCourseDetailQuery, CourseDetailDTO>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;
        private readonly ICurrentUser _currentUser;
        private readonly IMediaUrlSigner _mediaUrlSigner;

        public GetCourseDetailQueryHandler(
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

        public async Task<CourseDetailDTO> Handle(
            GetCourseDetailQuery request,
            CancellationToken cancellationToken)
        {
            //1. Parse caller role
            Role? role = null;
            if (_currentUser.IsAuthenticated && !string.IsNullOrWhiteSpace(_currentUser.Role))
            {
                if (!Enum.TryParse<Role>(_currentUser.Role, true, out var parsed))
                    throw new AuthenticateException("Invalid role");
                role = parsed;
            }

            // 2. Fetch Metadata first
            var courseMetadata = await _unitOfWork
                .GetRepository<ICourseRepository>()
                .GetCourseMetadataByID(request.CourseID, cancellationToken);

            if (courseMetadata == null)
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            // 3. Visibility guard: public / student → must be Published 
            bool isAdmin = role == Role.Admin;
            bool isTeacher = role == Role.Teacher;

            bool isOwner = isTeacher && _currentUser.Id.HasValue && courseMetadata.TeacherID == _currentUser.Id.Value;

            // Everybody else (students, visitors, other teachers) only knows published courses
            if (!isAdmin && !isOwner && courseMetadata.Status != CourseStatus.Published)
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            //4. Determine if detailed chapters are needed
            // Only Admin or the Teacher who owns the course is allowed to see the chapters/lessons content
            bool canViewChapters = isAdmin || isOwner;

            Course? course = null;
            if (canViewChapters)
            {
                course = await _unitOfWork
                    .GetRepository<ICourseRepository>()
                    .GetCourseDetailByID(request.CourseID, cancellationToken);
            }
            else
            {
                course = courseMetadata;
            }

            if (course == null)
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            //  5. Map to DTO 
            var dto = _mapper.Map<CourseDetailDTO>(course);

            // The chapters of the course are those of one version: the teacher sees the one being worked on, an
            // administrator the one waiting for review, and either may ask for another by its id
            if (canViewChapters)
            {
                var versions = course.Versions.OrderByDescending(v => v.Number).ToList();
                var viewing = request.VersionID.HasValue
                    ? versions.FirstOrDefault(v => v.CourseVersionID == request.VersionID.Value)
                        ?? throw new NotFoundException($"Version {request.VersionID} of the course is not found")
                    : (isAdmin
                        ? versions.FirstOrDefault(v => v.Status == CourseVersionStatus.InReview) ?? course.LiveVersion
                        : course.WorkingVersion ?? course.LiveVersion)
                      ?? versions.FirstOrDefault();

                dto.Chapters = viewing == null
                    ? new List<ChapterDTO>()
                    : dto.Chapters.Where(c => c.CourseVersionID == viewing.CourseVersionID).ToList();
                dto.ViewingVersionID = viewing?.CourseVersionID;

                foreach (var versionDto in dto.Versions)
                {
                    var source = versions.FirstOrDefault(v => v.CourseVersionID == versionDto.CourseVersionID);
                    if (source is { HasPendingChanges: true })
                    {
                        versionDto.PendingDetails = new PendingCourseDetailsDTO
                        {
                            Title = source.PendingTitle,
                            Description = source.PendingDescription,
                            Prerequisites = source.PendingPrerequisites,
                            LearningOutcomes = source.PendingLearningOutcomes,
                            GradeID = source.PendingGradeID,
                            SubjectID = source.PendingSubjectID,
                            ThumbnailName = source.PendingThumbnailName
                        };
                    }
                }
            }
            else
            {
                dto.Versions = new List<CourseVersionDTO>();
            }

            // 6. Apply visibility rules on DTO 
            // Students and anonymous users cannot see course content (only metadata)
            if (role == Role.Student || role == null)
            {
                dto.Chapters = new List<ChapterDTO>();
            }

            // Teachers can only see their own course's content
            if (isTeacher && _currentUser.Id.HasValue && course.TeacherID != _currentUser.Id.Value)
            {
                dto.Chapters = new List<ChapterDTO>();
            }

            // Only reached with chapters for an admin or the owning teacher: let them play the videos
            if (canViewChapters && dto.Chapters.Count > 0)
            {
                dto.ProtectVideos(_mediaUrlSigner);
            }

            return dto;
        }
    }
}
