using Application.Common;
using Application.Exceptions;
using Application.Interface;
using Application.Mapping;
using Application.Results;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Enum;
using Domain.OrderManagement.Aggregate;
using Domain.OrderManagement.ValueObject;
using FluentValidation;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Bundles
{
    public class BundleCourseDTO
    {
        public Guid CourseID { get; set; }
        public string Title { get; set; } = string.Empty;
        public decimal Price { get; set; }
    }

    public class BundleDTO
    {
        public Guid BundleID { get; set; }
        public string Title { get; set; } = string.Empty;
        public decimal Price { get; set; }

        /// <summary>What the courses cost bought one by one.</summary>
        public decimal OriginalPrice { get; set; }
        public bool IsActive { get; set; }
        public List<BundleCourseDTO> Courses { get; set; } = new();
    }

    // ---------------------------------------------------------------- the teacher

    public class CreateBundleCommand : IRequest<Guid>
    {
        public string Title { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public List<Guid> CourseIDs { get; set; } = new();
    }

    public class CreateBundleCommandValidator : AbstractValidator<CreateBundleCommand>
    {
        public CreateBundleCommandValidator()
        {
            RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
            RuleFor(x => x.Price).GreaterThan(0).Must(p => p == Math.Truncate(p)).WithMessage("Price must be a whole amount.");
            RuleFor(x => x.CourseIDs).NotNull()
                .Must(ids => ids != null && ids.Distinct().Count() is >= Bundle.MinCourses and <= Bundle.MaxCourses)
                .WithMessage($"Choose {Bundle.MinCourses} to {Bundle.MaxCourses} different courses.");
        }
    }

    public class CreateBundleCommandHandler : IRequestHandler<CreateBundleCommand, Guid>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public CreateBundleCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<Guid> Handle(CreateBundleCommand request, CancellationToken ct)
        {
            var teacherId = _currentUser.Id ?? throw new AuthenticateException("User must be authenticated.");
            var ids = request.CourseIDs.Distinct().ToList();

            var courses = await _db.Courses.AsNoTracking()
                .Where(c => ids.Contains(c.CourseID) && c.TeacherID == teacherId && c.Status == CourseStatus.Published)
                .ToListAsync(ct);
            if (courses.Count != ids.Count)
                throw new BadRequestException("A bundle can only hold your own courses that are on sale.");
            if (courses.Any(c => c.Price.Amount <= 0))
                throw new BadRequestException("A free course cannot be part of a bundle.");
            if (request.Price >= courses.Sum(c => c.Price.Amount))
                throw new BadRequestException("A bundle must be cheaper than its courses bought one by one.");

            var bundle = new Bundle(teacherId, request.Title, request.Price, ids);
            _unitOfWork.GetRepository<IBundleRepository>().Add(bundle);
            await _unitOfWork.CommitAsync(teacherId.ToString());
            return bundle.BundleID;
        }
    }

    public class SetBundleStatusCommand : IRequest<Unit>
    {
        public Guid BundleID { get; set; }
        public bool IsActive { get; set; }
    }

    public class SetBundleStatusCommandHandler : IRequestHandler<SetBundleStatusCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public SetBundleStatusCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<Unit> Handle(SetBundleStatusCommand request, CancellationToken ct)
        {
            var bundle = await _unitOfWork.GetRepository<IBundleRepository>().GetByIdAsync(request.BundleID, ct);
            if (bundle == null || bundle.TeacherID != _currentUser.Id)
                throw new NotFoundException("Bundle not found.");

            bundle.SetActive(request.IsActive);
            await _unitOfWork.CommitAsync(bundle.TeacherID.ToString());
            return Unit.Value;
        }
    }

    // ---------------------------------------------------------------- lists

    public class GetBundlesQuery : IRequest<List<BundleDTO>>
    {
        /// <summary>true: the caller's own bundles, switched off ones included; false: what is on sale.</summary>
        public bool Mine { get; set; }
    }

    public class GetBundlesQueryHandler : IRequestHandler<GetBundlesQuery, List<BundleDTO>>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetBundlesQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<List<BundleDTO>> Handle(GetBundlesQuery request, CancellationToken ct)
        {
            var query = _db.Bundles.AsNoTracking();
            query = request.Mine ? query.Where(b => b.TeacherID == _currentUser.Id) : query.Where(b => b.IsActive);
            // shortcut: no paging, add it when there are more bundles than one screen can show
            var bundles = await query.OrderByDescending(b => b.CreatedAt).Take(100).ToListAsync(ct);

            var ids = bundles.SelectMany(b => b.CourseIds).Distinct().ToList();
            var courses = (await _db.Courses.AsNoTracking().Where(c => ids.Contains(c.CourseID)).ToListAsync(ct))
                .ToDictionary(c => c.CourseID);

            return bundles
                // A bundle with a course that was taken off sale cannot be bought, so it is not offered
                .Where(b => request.Mine || b.CourseIds.All(id => courses.TryGetValue(id, out var c) && c.Status == CourseStatus.Published))
                .Select(b =>
                {
                    var inside = b.CourseIds.Where(courses.ContainsKey)
                        .Select(id => new BundleCourseDTO { CourseID = id, Title = courses[id].Title, Price = courses[id].Price.Amount })
                        .ToList();
                    return new BundleDTO
                    {
                        BundleID = b.BundleID,
                        Title = b.Title,
                        Price = b.Price,
                        OriginalPrice = inside.Sum(c => c.Price),
                        IsActive = b.IsActive,
                        Courses = inside
                    };
                })
                .ToList();
        }
    }

    // ---------------------------------------------------------------- the student buys

    public class BuyBundleCommand : IRequest<OrderDTO>
    {
        public Guid BundleID { get; set; }
    }

    public class BuyBundleCommandHandler : IRequestHandler<BuyBundleCommand, OrderDTO>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly IMapper _mapper;
        private readonly ICurrentUser _currentUser;
        private readonly IPaymentService _paymentService;

        public BuyBundleCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, IMapper mapper, ICurrentUser currentUser, IPaymentService paymentService)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _mapper = mapper;
            _currentUser = currentUser;
            _paymentService = paymentService;
        }

        public async Task<OrderDTO> Handle(BuyBundleCommand request, CancellationToken ct)
        {
            var studentId = _currentUser.Id ?? throw new AuthenticateException("User must be authenticated.");

            var bundle = await _db.Bundles.AsNoTracking().FirstOrDefaultAsync(b => b.BundleID == request.BundleID && b.IsActive, ct)
                ?? throw new NotFoundException("Bundle not found.");

            var found = await _db.Courses.AsNoTracking()
                .Where(c => bundle.CourseIds.Contains(c.CourseID) && c.Status == CourseStatus.Published)
                .ToListAsync(ct);
            if (found.Count != bundle.CourseIds.Count)
                throw new NotFoundException("Bundle not found.");
            var courses = bundle.CourseIds.Select(id => found.First(c => c.CourseID == id)).ToList();

            if (await _db.Enrollments.AsNoTracking().AnyAsync(e => e.StudentID == studentId && bundle.CourseIds.Contains(e.CourseID), ct))
                throw new ConflictException("You already have a course of this bundle.");

            var orderRepository = _unitOfWork.GetRepository<IOrderRepository>();
            var now = DateTime.UtcNow;
            var expired = new List<Order>();
            foreach (var course in courses)
            {
                var awaiting = await orderRepository.GetAwaitingPaymentOrder(studentId, course.CourseID, ct);
                if (awaiting == null)
                    continue;

                if (!awaiting.IsAwaitingPayment(now))
                    expired.Add(awaiting);
                else if (awaiting.BundleID == bundle.BundleID && !string.IsNullOrEmpty(awaiting.CheckoutUrl))
                    return _mapper.Map<OrderDTO>(awaiting);
                else
                    throw new ConflictException("You have a payment in progress for a course of this bundle. Finish it or wait for it to expire.");
            }
            await CancelAsync(expired, orderRepository);

            // Never more than the courses cost today, if their prices dropped since the bundle was made
            var total = Math.Min(bundle.Price, Math.Floor(courses.Sum(c => c.Price.Amount)));
            var shares = Bundle.Split(total, courses.Select(c => c.Price.Amount).ToList());

            var orders = new List<Order>();
            for (var i = 0; i < courses.Count; i++)
            {
                var order = new Order(Guid.NewGuid(), Commission.Create(Order.PLATFORM_COMMISSION_RATE, shares[i]), studentId, courses[i].CourseID, null);
                order.JoinBundle(bundle.BundleID, orders.FirstOrDefault()?.OrderCode);
                orders.Add(order);
            }

            try
            {
                await _unitOfWork.BeginTransactionAsync();
                foreach (var order in orders)
                    orderRepository.Add(order);
                await _unitOfWork.CommitAsync();
            }
            catch (DbUpdateException)
            {
                throw new ConflictException("An order for one of these courses was just created. Please try again.");
            }

            string checkoutUrl;
            try
            {
                checkoutUrl = await _paymentService.CreatePaymentLinkAsync(orders[0].OrderCode, total, $"Order {orders[0].OrderCode} for bundle {bundle.Title}");
            }
            catch
            {
                PlatformMetrics.PaymentLinkFailures.Add(1);
                await CancelAsync(orders, orderRepository);
                throw;
            }

            foreach (var order in orders)
                order.AttachCheckoutUrl(checkoutUrl);
            await _unitOfWork.CommitAsync();

            PlatformMetrics.OrdersCreated.Add(orders.Count, new KeyValuePair<string, object?>("kind", "paid"));
            return _mapper.Map<OrderDTO>(orders[0]);
        }

        private async Task CancelAsync(List<Order> orders, IOrderRepository orderRepository)
        {
            if (orders.Count == 0)
                return;

            foreach (var order in orders)
            {
                order.Cancel();
                foreach (var coupon in await orderRepository.GetCouponsByIds(order.CouponIds))
                    coupon.Release();
            }

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync();
        }
    }
}
