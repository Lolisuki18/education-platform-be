using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.EnrollmentManagement.Aggregate;
using Domain.EnrollmentManagement.ValueObject;
using Mediation;

namespace Application.Features.Enrollments.Queries
{
    /// <summary>What the student would keep and lose by moving to the version on sale. Nothing is changed.</summary>
    public class GetUpgradePreviewQuery : IRequest<Application.Results.UpgradePreviewDTO>
    {
        public Guid EnrollmentID { get; set; }
    }

    public class GetUpgradePreviewQueryHandler : IRequestHandler<GetUpgradePreviewQuery, Application.Results.UpgradePreviewDTO>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public GetUpgradePreviewQueryHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<Application.Results.UpgradePreviewDTO> Handle(GetUpgradePreviewQuery request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var repository = _unitOfWork.GetRepository<IEnrollmentRepository>();
            var enrollment = await repository.GetByIdAsync(request.EnrollmentID, cancellationToken);
            if (enrollment == null || enrollment.StudentID != _currentUser.Id.Value)
                throw new ForbiddenException("Not authorized to view this enrollment.");

            return Application.Results.UpgradePreviewDTO.From(await repository.PreviewUpgrade(request.EnrollmentID, cancellationToken));
        }
    }
}
