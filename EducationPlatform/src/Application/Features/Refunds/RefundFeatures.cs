using Application.Exceptions;
using Application.Interface;
using Application.Options;
using Application.Results;
using Domain.Common.Interfaces;
using Domain.EnrollmentManagement.Aggregate;
using Domain.Exceptions;
using Domain.OrderManagement.Aggregate;
using Domain.OrderManagement.Enum;
using FluentValidation;
using Mediation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Application.Features.Refunds
{
    public class RefundRequestDTO
    {
        public Guid RefundRequestID { get; set; }
        public Guid OrderID { get; set; }
        public long OrderCode { get; set; }
        public Guid CourseID { get; set; }
        public string CourseTitle { get; set; } = string.Empty;
        public Guid StudentID { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Reason { get; set; } = string.Empty;
        public RefundStatus Status { get; set; }
        public DateTime RequestedAt { get; set; }
        public DateTime? ResolvedAt { get; set; }
        public string? ResolutionNote { get; set; }
    }

    internal static class RefundProjection
    {
        public static IQueryable<RefundRequestDTO> Project(IQueryable<RefundRequest> query) =>
            query.Select(r => new RefundRequestDTO
            {
                RefundRequestID = r.RefundRequestID,
                OrderID = r.OrderID,
                OrderCode = r.Order.OrderCode,
                CourseID = r.CourseID,
                CourseTitle = r.Course.Title,
                StudentID = r.StudentID,
                StudentName = r.Student.Name,
                Amount = r.Amount,
                Reason = r.Reason,
                Status = r.Status,
                RequestedAt = r.RequestedAt,
                ResolvedAt = r.ResolvedAt,
                ResolutionNote = r.ResolutionNote
            });
    }

    // ---------------------------------------------------------------- the student asks

    public class RequestRefundCommand : IRequest<Guid>
    {
        public Guid OrderID { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    public class RequestRefundCommandValidator : AbstractValidator<RequestRefundCommand>
    {
        public RequestRefundCommandValidator()
        {
            RuleFor(x => x.OrderID).NotEmpty();
            RuleFor(x => x.Reason).NotEmpty().MaximumLength(RefundRequest.MaxReasonLength);
        }
    }

    public class RequestRefundCommandHandler : IRequestHandler<RequestRefundCommand, Guid>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;
        private readonly TimeProvider _time;
        private readonly RefundOptions _options;

        public RequestRefundCommandHandler(
            IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser, TimeProvider time, IOptions<RefundOptions> options)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
            _time = time;
            _options = options.Value;
        }

        public async Task<Guid> Handle(RequestRefundCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var studentId = _currentUser.Id.Value;

            var order = await _db.Orders.AsNoTracking()
                .Where(o => o.OrderID == request.OrderID)
                .Select(o => new { o.StudentID, o.CourseID, o.Status, o.PaidAt, Amount = o.PlatformAmount + o.TeacherAmount })
                .FirstOrDefaultAsync(ct);
            // Somebody else's order does not exist for this student
            if (order == null || order.StudentID != studentId)
                throw new NotFoundException("Order not found");

            if (order.Status != OrderStatus.Paid)
                throw new BadRequestException("Only a paid order can be refunded.");
            if (order.Amount <= 0)
                throw new BadRequestException("The order was free: there is nothing to refund.");

            var now = _time.GetUtcNow().UtcDateTime;
            if (order.PaidAt == null || now > order.PaidAt.Value.AddDays(_options.WindowDays))
                throw new BadRequestException($"A refund can only be asked for within {_options.WindowDays} days of paying.");

            var progress = await _db.Enrollments.AsNoTracking()
                .Where(e => e.StudentID == studentId && e.CourseID == order.CourseID)
                .Select(e => new
                {
                    Rate = e.CourseProgress.CompletionRate,
                    HasCertificate = _db.Certificates.Any(c => c.EnrollmentID == e.EnrollmentID)
                })
                .FirstOrDefaultAsync(ct)
                ?? throw new BadRequestException("You are not enrolled in this course.");
            if (progress.HasCertificate || progress.Rate > _options.MaxCompletionPercent)
                throw new BadRequestException($"A refund is only possible before you have finished more than {_options.MaxCompletionPercent:0.##}% of the course.");

            var repository = _unitOfWork.GetRepository<IRefundRequestRepository>();
            if (await repository.ExistsForOrderAsync(request.OrderID, ct))
                throw new ConflictException("A refund was already asked for this order.");

            RefundRequest refund;
            try
            {
                refund = new RefundRequest(request.OrderID, studentId, order.CourseID, order.Amount, request.Reason, now);
            }
            catch (DomainException ex)
            {
                throw new BadRequestException(ex.Message);
            }
            repository.Add(refund);

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(studentId.ToString());
            return refund.RefundRequestID;
        }
    }

    // ---------------------------------------------------------------- lists

    public class GetMyRefundRequestsQuery : IRequest<List<RefundRequestDTO>>
    {
    }

    public class GetMyRefundRequestsQueryHandler : IRequestHandler<GetMyRefundRequestsQuery, List<RefundRequestDTO>>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetMyRefundRequestsQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<List<RefundRequestDTO>> Handle(GetMyRefundRequestsQuery request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            return await RefundProjection.Project(
                    _db.RefundRequests.AsNoTracking().Where(r => r.StudentID == _currentUser.Id.Value).OrderByDescending(r => r.RequestedAt))
                .ToListAsync(ct);
        }
    }

    public class GetRefundRequestsQuery : IRequest<PagedResult<RefundRequestDTO>>
    {
        /// <summary>Only this status; null = all. The worklist is <see cref="RefundStatus.Pending"/>.</summary>
        public RefundStatus? Status { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class GetRefundRequestsQueryHandler : IRequestHandler<GetRefundRequestsQuery, PagedResult<RefundRequestDTO>>
    {
        private readonly IApplicationDBContext _db;

        public GetRefundRequestsQueryHandler(IApplicationDBContext db)
        {
            _db = db;
        }

        public async Task<PagedResult<RefundRequestDTO>> Handle(GetRefundRequestsQuery request, CancellationToken ct)
        {
            var pageIndex = Application.Common.Paging.NormalizePageIndex(request.PageIndex);
            var pageSize = Application.Common.Paging.NormalizePageSize(request.PageSize);

            var query = _db.RefundRequests.AsNoTracking();
            if (request.Status.HasValue)
                query = query.Where(r => r.Status == request.Status.Value);

            var total = await query.CountAsync(ct);
            // The ones waiting longest first: that is the order to work through them
            var items = await RefundProjection.Project(query.OrderBy(r => r.RequestedAt).ThenBy(r => r.RefundRequestID)
                    .Skip((pageIndex - 1) * pageSize).Take(pageSize))
                .ToListAsync(ct);

            return new PagedResult<RefundRequestDTO> { Items = items, PageIndex = pageIndex, PageSize = pageSize, TotalItems = total };
        }
    }

    // ---------------------------------------------------------------- the administrator decides

    public class ResolveRefundRequestCommand : IRequest<Unit>
    {
        public Guid RefundRequestID { get; set; }

        /// <summary>true: the money was returned (<see cref="Note"/> is the transfer reference); false: refused (<see cref="Note"/> is why).</summary>
        public bool Approve { get; set; }
        public string Note { get; set; } = string.Empty;
    }

    public class ResolveRefundRequestCommandValidator : AbstractValidator<ResolveRefundRequestCommand>
    {
        public ResolveRefundRequestCommandValidator()
        {
            RuleFor(x => x.RefundRequestID).NotEmpty();
            RuleFor(x => x.Note).NotEmpty().WithMessage("A note is required: the refund reference, or the reason for refusing.")
                .MaximumLength(RefundRequest.MaxNoteLength);
        }
    }

    public class ResolveRefundRequestCommandHandler : IRequestHandler<ResolveRefundRequestCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;
        private readonly TimeProvider _time;
        private readonly INotificationService _notificationService;

        public ResolveRefundRequestCommandHandler(
            IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser, TimeProvider time, INotificationService notificationService)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
            _time = time;
            _notificationService = notificationService;
        }

        public async Task<Unit> Handle(ResolveRefundRequestCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var adminId = _currentUser.Id.Value;

            var refund = await _unitOfWork.GetRepository<IRefundRequestRepository>().GetByIdAsync(request.RefundRequestID, ct)
                ?? throw new NotFoundException("Refund request not found.");

            try
            {
                var now = _time.GetUtcNow().UtcDateTime;
                if (request.Approve)
                    refund.Approve(adminId, request.Note, now);
                else
                    refund.Reject(adminId, request.Note, now);
            }
            catch (DomainException ex)
            {
                // Deciding twice is a conflict with the current state, not a server fault
                throw new ConflictException(ex.Message);
            }

            var courseTitle = await _db.Courses.AsNoTracking().Where(c => c.CourseID == refund.CourseID).Select(c => c.Title).FirstOrDefaultAsync(ct) ?? string.Empty;

            if (request.Approve)
            {
                var order = await _unitOfWork.GetRepository<IOrderRepository>().GetByIdAsync(refund.OrderID, ct)
                    ?? throw new NotFoundException("The order of this refund was not found.");
                order.Refund();

                // The course goes back: its progress, answers and certificate go with the enrollment, and the student can buy it again
                var enrollmentId = await _db.Enrollments.AsNoTracking()
                    .Where(e => e.StudentID == refund.StudentID && e.CourseID == refund.CourseID)
                    .Select(e => (Guid?)e.EnrollmentID)
                    .FirstOrDefaultAsync(ct);
                // Another paid order for the same course (bought again) still entitles the student to it
                var paidElsewhere = await _db.Orders.AsNoTracking().AnyAsync(o => o.OrderID != refund.OrderID
                    && o.StudentID == refund.StudentID && o.CourseID == refund.CourseID && o.Status == OrderStatus.Paid, ct);
                if (enrollmentId.HasValue && !paidElsewhere)
                    _unitOfWork.GetRepository<IEnrollmentRepository>().Delete(enrollmentId.Value);
            }

            // Delivered after the commit below, so the student is never told about a decision that was rolled back
            await _notificationService.SendAsync(
                refund.StudentID.ToString(),
                request.Approve ? "Your refund was approved" : "Your refund request was declined",
                request.Approve
                    ? $"The money for \"{courseTitle}\" is being returned to you and the course was removed from your account."
                    : $"Your refund request for \"{courseTitle}\" was declined: {refund.ResolutionNote}",
                ct);

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(adminId.ToString());
            return Unit.Value;
        }
    }
}
