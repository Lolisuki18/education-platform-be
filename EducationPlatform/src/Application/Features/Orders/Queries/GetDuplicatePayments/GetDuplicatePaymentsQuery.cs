using Application.Interface;
using Application.Results;
using Domain.OrderManagement.Enum;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Orders.Queries.GetDuplicatePayments
{
    public class GetDuplicatePaymentsQuery : IRequest<PagedResult<DuplicatePaymentDTO>>
    {
        /// <summary>Only this status; null = all. The refund worklist is <see cref="DuplicatePaymentStatus.Open"/>.</summary>
        public DuplicatePaymentStatus? Status { get; set; }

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

    public class GetDuplicatePaymentsQueryHandler : IRequestHandler<GetDuplicatePaymentsQuery, PagedResult<DuplicatePaymentDTO>>
    {
        private readonly IApplicationDBContext _context;

        public GetDuplicatePaymentsQueryHandler(IApplicationDBContext context)
        {
            _context = context;
        }

        public async Task<PagedResult<DuplicatePaymentDTO>> Handle(GetDuplicatePaymentsQuery request, CancellationToken cancellationToken)
        {
            var query = _context.DuplicatePayments.AsNoTracking();

            if (request.Status.HasValue)
                query = query.Where(d => d.Status == request.Status.Value);

            var total = await query.CountAsync(cancellationToken);

            // Oldest unresolved first would hide new ones behind a long list; newest first, with the id as a stable tie-breaker
            var items = await query
                .OrderByDescending(d => d.DetectedAt)
                .ThenBy(d => d.DuplicatePaymentID)
                .Skip((request.PageIndex - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(d => new DuplicatePaymentDTO
                {
                    DuplicatePaymentID = d.DuplicatePaymentID,
                    OrderID = d.OrderID,
                    OrderCode = d.Order.OrderCode,
                    StudentID = d.StudentID,
                    StudentName = d.Student.Name,
                    StudentEmail = d.Student.Email,
                    CourseID = d.CourseID,
                    CourseTitle = d.Course.Title,
                    Amount = d.Amount,
                    DetectedAt = d.DetectedAt,
                    Status = d.Status,
                    ResolvedAt = d.ResolvedAt,
                    ResolvedByUserID = d.ResolvedByUserID,
                    ResolutionNote = d.ResolutionNote
                })
                .ToListAsync(cancellationToken);

            return new PagedResult<DuplicatePaymentDTO>
            {
                Items = items.AsReadOnly(),
                PageIndex = request.PageIndex,
                PageSize = request.PageSize,
                TotalItems = total
            };
        }
    }
}
