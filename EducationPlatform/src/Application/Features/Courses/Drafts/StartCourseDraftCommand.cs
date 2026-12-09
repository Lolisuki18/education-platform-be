using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Mediation;

namespace Application.Features.Courses.Drafts
{
    /// <summary>The teacher of a published course starts a new version of its content, as a copy of the current one.</summary>
    public class StartCourseDraftCommand : IRequest<Guid>
    {
        public Guid CourseID { get; set; }

        /// <summary>Start from this older version instead of the newest one (to go back to it).</summary>
        public Guid? BasedOnVersionID { get; set; }
    }

    public class StartCourseDraftCommandHandler : IRequestHandler<StartCourseDraftCommand, Guid>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public StartCourseDraftCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<Guid> Handle(StartCourseDraftCommand request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var course = await _unitOfWork.GetRepository<ICourseRepository>()
                .GetCourseForEditing(request.CourseID, cancellationToken)
                ?? throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            // A course of somebody else does not exist for this teacher
            if (course.TeacherID != _currentUser.Id.Value)
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            var draft = course.StartDraft(_currentUser.Id.Value, request.BasedOnVersionID);

            // The course was loaded with tracking: the new version and its copied content are saved as they are
            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(_currentUser.Id.Value.ToString());

            return draft.CourseVersionID;
        }
    }
}
