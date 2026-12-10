using Application.Exceptions;
using Application.Interface;
using Application.Mapping;
using Application.Results;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Enum;
using Domain.EnrollmentManagement.Aggregate;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Courses.Wishlist
{
    // ---------------------------------------------------------------- save / forget a course

    public class SetWishlistCommand : IRequest<Unit>
    {
        public Guid CourseID { get; set; }

        /// <summary>true: save it; false: forget it. Doing either twice is harmless.</summary>
        public bool Saved { get; set; }
    }

    public class SetWishlistCommandHandler : IRequestHandler<SetWishlistCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public SetWishlistCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<Unit> Handle(SetWishlistCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var studentId = _currentUser.Id.Value;
            var repository = _unitOfWork.GetRepository<IWishlistRepository>();

            if (!request.Saved)
            {
                await repository.RemoveAsync(studentId, request.CourseID, ct);
                return Unit.Value;
            }

            // Only a course that is on sale can be saved
            if (!await _db.Courses.AsNoTracking().AnyAsync(c => c.CourseID == request.CourseID && c.Status == CourseStatus.Published, ct))
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            if (await repository.ExistsAsync(studentId, request.CourseID, ct))
                return Unit.Value;

            repository.Add(new WishlistItem(studentId, request.CourseID));
            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(studentId.ToString());
            return Unit.Value;
        }
    }

    // ---------------------------------------------------------------- the saved courses

    public class GetWishlistQuery : IRequest<PagedResult<CourseDTO>>
    {
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class GetWishlistQueryHandler : IRequestHandler<GetWishlistQuery, PagedResult<CourseDTO>>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetWishlistQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<PagedResult<CourseDTO>> Handle(GetWishlistQuery request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var studentId = _currentUser.Id.Value;

            var pageIndex = Application.Common.Paging.NormalizePageIndex(request.PageIndex);
            var pageSize = Application.Common.Paging.NormalizePageSize(request.PageSize);

            // A course taken off sale since it was saved is not shown
            var saved = _db.WishlistItems.AsNoTracking()
                .Where(w => w.StudentID == studentId)
                .Join(_db.Courses.Where(c => c.Status == CourseStatus.Published), w => w.CourseID, c => c.CourseID, (w, c) => new { w.AddedAt, Course = c });

            var total = await saved.CountAsync(ct);
            var items = await saved.OrderByDescending(x => x.AddedAt).Select(x => x.Course)
                .Skip((pageIndex - 1) * pageSize).Take(pageSize)
                .ProjectToDto()
                .ToListAsync(ct);

            return new PagedResult<CourseDTO> { Items = items, PageIndex = pageIndex, PageSize = pageSize, TotalItems = total };
        }
    }

    // ---------------------------------------------------------------- what to learn next

    public class GetRecommendedCoursesQuery : IRequest<List<CourseDTO>>
    {
        public int Limit { get; set; } = 10;
    }

    /// <summary>
    /// Courses of the same subjects and grades as the ones the student took or saved, the best matches first and, among equal
    /// matches, the most popular. A student with no history gets the most popular courses. Courses already owned are left out.
    /// </summary>
    public class GetRecommendedCoursesQueryHandler : IRequestHandler<GetRecommendedCoursesQuery, List<CourseDTO>>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetRecommendedCoursesQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<List<CourseDTO>> Handle(GetRecommendedCoursesQuery request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var studentId = _currentUser.Id.Value;
            var limit = Math.Clamp(request.Limit, 1, 50);

            var interests = await _db.Courses.AsNoTracking()
                .Where(c => _db.Enrollments.Any(e => e.StudentID == studentId && e.CourseID == c.CourseID)
                         || _db.WishlistItems.Any(w => w.StudentID == studentId && w.CourseID == c.CourseID))
                .Select(c => new { c.SubjectID, c.GradeID })
                .ToListAsync(ct);
            var subjects = interests.Select(i => i.SubjectID).Distinct().ToList();
            var grades = interests.Select(i => i.GradeID).Distinct().ToList();

            var candidates = _db.Courses.AsNoTracking()
                .Where(c => c.Status == CourseStatus.Published
                    && c.TeacherID != studentId
                    && !_db.Enrollments.Any(e => e.StudentID == studentId && e.CourseID == c.CourseID));

            return await candidates
                .OrderByDescending(c => (subjects.Contains(c.SubjectID) ? 2 : 0) + (grades.Contains(c.GradeID) ? 1 : 0))
                .ThenByDescending(c => _db.Enrollments.Count(e => e.CourseID == c.CourseID))
                .ThenByDescending(c => c.CreatedAt)
                .Take(limit)
                .ProjectToDto()
                .ToListAsync(ct);
        }
    }
}
