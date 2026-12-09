using Mediation;
using Domain.Common.Interfaces;
using Application.Interface;
using Application.Exceptions;
using Domain.EnrollmentManagement.Aggregate;

namespace Application.Features.Enrollments.Commands
{
    /// <summary>The student moves to the version of the course that is on sale now, keeping their progress on what did not change.</summary>
    public class UpgradeEnrollmentCommand : IRequest<Unit>
    {
        public Guid EnrollmentID { get; set; }
    }

    public class UpgradeEnrollmentCommandHandler : IRequestHandler<UpgradeEnrollmentCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public UpgradeEnrollmentCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<Unit> Handle(UpgradeEnrollmentCommand request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var repository = _unitOfWork.GetRepository<IEnrollmentRepository>();
            var enrollment = await repository.GetByIdAsync(request.EnrollmentID, cancellationToken);
            if (enrollment == null || enrollment.StudentID != _currentUser.Id.Value)
                throw new ForbiddenException("Not authorized to update this enrollment.");

            await _unitOfWork.BeginTransactionAsync();
            await repository.MigrateToLiveVersion(request.EnrollmentID, cancellationToken);
            await _unitOfWork.CommitAsync(_currentUser.Id.Value.ToString());

            return Unit.Value;
        }
    }
}
