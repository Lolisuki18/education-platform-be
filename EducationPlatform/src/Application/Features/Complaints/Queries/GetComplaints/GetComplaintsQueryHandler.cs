using Application.Results;
using Application.Mapping;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Domain.IdentityManagement.Enum;
using Mediation;
using Application.Interface;

namespace Application.Features.Complaints.Queries.GetComplaints
{
    public class GetComplaintsQueryHandler : IRequestHandler<GetComplaintsQuery, PagedResult<ComplaintDTO>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;
        private readonly ICurrentUser _currentUser;

        public GetComplaintsQueryHandler(IUnitOfWork unitOfWork, IMapper mapper, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _currentUser = currentUser;
        }

        public async Task<PagedResult<ComplaintDTO>> Handle(GetComplaintsQuery request, CancellationToken cancellationToken)
        {
            Guid? teacherId = null;
            if (string.Equals(_currentUser.Role, Role.Teacher.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                teacherId = _currentUser.Id;
            }

            var repository = _unitOfWork.GetRepository<IComplaintRepository>();
            var complaints = await repository.GetComplaintsAsync(request.Status, teacherId, request.PageIndex, request.PageSize, cancellationToken);
            var total = await repository.CountComplaintsAsync(request.Status, teacherId, cancellationToken);

            return new PagedResult<ComplaintDTO>
            {
                Items = _mapper.Map<IEnumerable<ComplaintDTO>>(complaints).ToList().AsReadOnly(),
                PageIndex = request.PageIndex,
                PageSize = request.PageSize,
                TotalItems = total
            };
        }
    }
}
