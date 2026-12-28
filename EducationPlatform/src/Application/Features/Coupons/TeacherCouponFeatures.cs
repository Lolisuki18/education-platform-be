using Application.Exceptions;
using Application.Interface;
using Application.Mapping;
using Application.Results;
using Domain.Common.Interfaces;
using Domain.OrderManagement.Aggregate;
using Domain.OrderManagement.Enum;
using FluentValidation;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Coupons
{
    // Coupons a teacher makes for their own courses. The discount comes out of the teacher's share (see CreateOrder).

    public class CreateTeacherCouponCommand : IRequest<Guid>
    {
        public Guid CourseID { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal DiscountAmount { get; set; }

        /// <summary>1-100: take a percentage off instead of DiscountAmount (which is then ignored).</summary>
        public int? DiscountPercent { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime ExpiredDate { get; set; }
        public int MaxUsage { get; set; }
    }

    public class CreateTeacherCouponCommandValidator : AbstractValidator<CreateTeacherCouponCommand>
    {
        public CreateTeacherCouponCommandValidator()
        {
            RuleFor(x => x.CourseID).NotEmpty();
            RuleFor(x => x.Code).NotEmpty().Length(3, 50);
            RuleFor(x => x.Description).MaximumLength(1000);
            RuleFor(x => x.DiscountAmount).GreaterThan(0).When(x => !x.DiscountPercent.HasValue);
            RuleFor(x => x.DiscountPercent).InclusiveBetween(1, 100).When(x => x.DiscountPercent.HasValue);
            RuleFor(x => x.MaxUsage).GreaterThan(0);
            RuleFor(x => x.StartDate).LessThan(x => x.ExpiredDate);
            RuleFor(x => x.ExpiredDate).GreaterThan(_ => DateTime.UtcNow);
        }
    }

    public class CreateTeacherCouponCommandHandler : IRequestHandler<CreateTeacherCouponCommand, Guid>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public CreateTeacherCouponCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<Guid> Handle(CreateTeacherCouponCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var teacherId = _currentUser.Id.Value;

            if (!await _db.Courses.AsNoTracking().AnyAsync(c => c.CourseID == request.CourseID && c.TeacherID == teacherId, ct))
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            var repository = _unitOfWork.GetRepository<ICouponRepository>();
            if (await repository.ExistsByCodeAsync(request.Code, ct))
                throw new ConflictException($"Coupon code '{request.Code}' already exists.");

            var coupon = new Coupon(Guid.NewGuid(), request.Code, request.Description, request.DiscountAmount,
                request.StartDate, request.ExpiredDate, request.MaxUsage, request.DiscountPercent, request.CourseID,
                fundedByTeacher: true);
            repository.Add(coupon);
            await _unitOfWork.CommitAsync(teacherId.ToString());
            return coupon.CouponID;
        }
    }

    public class GetTeacherCouponsQuery : IRequest<List<CouponDTO>>
    {
    }

    public class GetTeacherCouponsQueryHandler : IRequestHandler<GetTeacherCouponsQuery, List<CouponDTO>>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;
        private readonly IMapper _mapper;

        public GetTeacherCouponsQueryHandler(IApplicationDBContext db, ICurrentUser currentUser, IMapper mapper)
        {
            _db = db;
            _currentUser = currentUser;
            _mapper = mapper;
        }

        public async Task<List<CouponDTO>> Handle(GetTeacherCouponsQuery request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var teacherId = _currentUser.Id.Value;

            var coupons = await _db.Coupons.AsNoTracking()
                .Where(c => c.Type == CouponType.Teacher && _db.Courses.Any(x => x.CourseID == c.CourseID && x.TeacherID == teacherId))
                .OrderByDescending(c => c.CreatedAt)
                .ToListAsync(ct);

            return _mapper.Map<List<CouponDTO>>(coupons);
        }
    }

    public class SetTeacherCouponStatusCommand : IRequest<Unit>
    {
        public Guid CouponID { get; set; }
        public bool IsActive { get; set; }
    }

    public class SetTeacherCouponStatusCommandHandler : IRequestHandler<SetTeacherCouponStatusCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public SetTeacherCouponStatusCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<Unit> Handle(SetTeacherCouponStatusCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var teacherId = _currentUser.Id.Value;

            var coupon = await _unitOfWork.GetRepository<ICouponRepository>().GetByIdAsync(request.CouponID, ct);
            if (coupon == null || coupon.Type != CouponType.Teacher
                || !await _db.Courses.AsNoTracking().AnyAsync(c => c.CourseID == coupon.CourseID && c.TeacherID == teacherId, ct))
                throw new NotFoundException("Coupon not found.");

            if (!request.IsActive)
                coupon.Deactivate();
            else if (coupon.ExpiredDate <= DateTime.UtcNow)
                throw new ConflictException("Expired coupons cannot be reactivated.");
            else
                coupon.Activate();

            try
            {
                await _unitOfWork.CommitAsync(teacherId.ToString());
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException("The coupon was just used. Please try again.");
            }
            return Unit.Value;
        }
    }
}
