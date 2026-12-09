using Application.Exceptions;
using Domain.CourseManagement.Aggregate;
using Domain.Common.Interfaces;
using Mediation;
using Application.Interface;

namespace Application.Features.Courses.ReviewCourse
{

    public class ReviewCourseCommandHandler : IRequestHandler<ReviewCourseCommand>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;
        private readonly Editing.ReleasedFileCleaner _fileCleaner;

        public ReviewCourseCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser, Editing.ReleasedFileCleaner fileCleaner)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
            _fileCleaner = fileCleaner;
        }

        public async Task Handle(ReviewCourseCommand request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            // ---------- 1. Load the Aggregate ----------
            var course = await _unitOfWork
                .GetRepository<ICourseRepository>()
                .GetCourseForReview(request.CourseID, cancellationToken);

            if (course == null)
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            // ---------- 2. Convert DTO tuples for domain method ----------
            var violatedChapters = request.ViolatedChapters?
                .Select(x => (x.ViolatedChapterId, x.AdminNote))
                .ToList();

            var pictureBefore = course.ThumbnailName;

            // ---------- 3. Delegate ALL business logic to the Domain Aggregate ----------
            var violatedPolicies = course.ReviewCourse(
                request.ViolatedPolicyIDs,
                violatedChapters,
                request.AdminNote,
                _currentUser.Id.Value);

            // ---------- 4. Persist ----------
            // The course was loaded with tracking: its versions, chapters and violated policies are saved as they are
            await _unitOfWork.BeginTransactionAsync();

            await _unitOfWork.CommitAsync(_currentUser.Id.Value.ToString());

            // An approved version may have replaced the picture of the course: the old one is deleted once nothing shows it
            if (pictureBefore != null && course.ThumbnailName != pictureBefore)
                await _fileCleaner.DeleteUnusedAsync(new[] { pictureBefore });
        }
    }
}
