using Application.Results;
using Mediation;
using Domain.Common.Interfaces;
using Application.Mapping;
using Application.Interface;
using Application.Exceptions;
using Domain.EnrollmentManagement.Aggregate;

namespace Application.Features.Enrollments.Queries
{
    public class GetStudentEnrollmentsQuery : IRequest<PagedResult<EnrollmentDTO>>
    {
        private int _pageIndex = 1;
        public int PageIndex
        {
            get => _pageIndex;
            set => _pageIndex = Application.Common.Paging.NormalizePageIndex(value);
        }
        private int _pageSize = Application.Common.Paging.DefaultPageSize;
        public int PageSize
        {
            get => _pageSize;
            set => _pageSize = Application.Common.Paging.NormalizePageSize(value);
        }
    }

    public class GetStudentEnrollmentsQueryHandler : IRequestHandler<GetStudentEnrollmentsQuery, PagedResult<EnrollmentDTO>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;
        private readonly ICurrentUser _currentUser;

        public GetStudentEnrollmentsQueryHandler(IUnitOfWork unitOfWork, IMapper mapper, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
            _currentUser = currentUser;
        }

        public async Task<PagedResult<EnrollmentDTO>> Handle(GetStudentEnrollmentsQuery request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var repository = _unitOfWork.GetRepository<IEnrollmentRepository>();

            var list = await repository.GetStudentEnrollments(_currentUser.Id.Value, request.PageIndex, request.PageSize, cancellationToken);
            var total = await repository.CountStudentEnrollments(_currentUser.Id.Value, cancellationToken);

            return new PagedResult<EnrollmentDTO>
            {
                Items = _mapper.Map<IEnumerable<EnrollmentDTO>>(list).ToList().AsReadOnly(),
                PageIndex = request.PageIndex,
                PageSize = request.PageSize,
                TotalItems = total
            };
        }
    }
}
