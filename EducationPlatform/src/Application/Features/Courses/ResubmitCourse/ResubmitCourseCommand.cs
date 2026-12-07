using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Mediation;

namespace Application.Features.Courses.ResubmitCourse
{
    /// <summary>The teacher of a rejected course asks the administrators to review it again.</summary>
    public class ResubmitCourseCommand : IRequest
    {
        public Guid CourseID { get; set; }
    }

    public class ResubmitCourseCommandHandler : IRequestHandler<ResubmitCourseCommand>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public ResubmitCourseCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task Handle(ResubmitCourseCommand request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var repository = _unitOfWork.GetRepository<ICourseRepository>();
            var course = await repository.GetByIdAsync(request.CourseID, cancellationToken)
                ?? throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            // A course of somebody else does not exist for this teacher
            if (course.TeacherID != _currentUser.Id.Value)
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            course.Resubmit(_currentUser.Id.Value);

            await _unitOfWork.BeginTransactionAsync();
            await repository.UpdateAsync(course.CourseID, course, cancellationToken);
            await _unitOfWork.CommitAsync(_currentUser.Id.Value.ToString());
        }
    }
}
