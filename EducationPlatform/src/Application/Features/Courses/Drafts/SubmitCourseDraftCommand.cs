using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Mediation;

namespace Application.Features.Courses.Drafts
{
    /// <summary>The teacher sends the draft of a new version to the administrators.</summary>
    public class SubmitCourseDraftCommand : IRequest
    {
        public Guid CourseID { get; set; }
    }

    public class SubmitCourseDraftCommandHandler : IRequestHandler<SubmitCourseDraftCommand>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public SubmitCourseDraftCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task Handle(SubmitCourseDraftCommand request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            // The chapters are needed to know the draft is not empty
            var course = await _unitOfWork.GetRepository<ICourseRepository>()
                .GetCourseForEditing(request.CourseID, cancellationToken)
                ?? throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            if (course.TeacherID != _currentUser.Id.Value)
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            course.SubmitDraft(_currentUser.Id.Value);

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(_currentUser.Id.Value.ToString());
        }
    }
}
