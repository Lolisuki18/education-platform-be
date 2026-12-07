using Application.Results;
using Mediation;
using Domain.Common.Interfaces;
using Application.Exceptions;
using Domain.AcademicManagement.Aggregate;
using Application.Mapping;

namespace Application.Features.Academic.Queries.GetSubjects
{
    public class GetSubjectsQuery : IRequest<IEnumerable<SubjectDTO>>
    {
        public bool IncludeInactive { get; set; } = false;
    }

    public class GetSubjectsQueryHandler : IRequestHandler<GetSubjectsQuery, IEnumerable<SubjectDTO>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public GetSubjectsQueryHandler(IUnitOfWork unitOfWork, IMapper mapper)
        {
            _unitOfWork = unitOfWork;
            _mapper = mapper;
        }

        public async Task<IEnumerable<SubjectDTO>> Handle(GetSubjectsQuery request, CancellationToken cancellationToken)
        {
            var list = await _unitOfWork
                .GetRepository<ISubjectRepository>()
                .GetAllAsync(cancellationToken);

            if (!request.IncludeInactive)
            {
                list = list.Where(s => s.IsActive).ToList();
            }

            if (list == null || !list.Any())
                throw new NotFoundException("Subject list is empty or was not found");

            return _mapper.Map<IEnumerable<SubjectDTO>>(list);
        }
    }
}
