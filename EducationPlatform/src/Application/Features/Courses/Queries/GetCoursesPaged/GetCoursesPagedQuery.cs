using Application.Results;
using Mediation;
using Application.Interface;
using Application.Mapping;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Domain.CourseManagement.Enum;
using Domain.IdentityManagement.Enum;

namespace Application.Features.Courses.Queries.GetCoursesPaged
{
    public class GetCoursesPagedQuery : IRequest<PagedResult<CourseDTO>>
    {
        public string? Title { get; set; }
        public string? Status { get; set; }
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

    public class GetCoursesPagedQueryHandler : IRequestHandler<GetCoursesPagedQuery, PagedResult<CourseDTO>>
    {
        private readonly IApplicationDBContext _context;
        private readonly ICurrentUser _currentUser;

        public GetCoursesPagedQueryHandler(IApplicationDBContext context, ICurrentUser currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<PagedResult<CourseDTO>> Handle(GetCoursesPagedQuery request, CancellationToken cancellationToken)
        {
            var query = _context.Courses
                .AsNoTracking()
                .Include(c => c.Teacher)
                .Include(c => c.Grade)
                .Include(c => c.Subject)
                .AsQueryable();

            // Filter by teacher if role is Teacher
            if (_currentUser.IsAuthenticated && _currentUser.Role == "Teacher")
            {
                query = query.Where(c => c.TeacherID == _currentUser.Id);
            }

            // Filter by Title
            if (!string.IsNullOrWhiteSpace(request.Title))
            {
                var pattern = Application.Common.SearchPattern.Contains(request.Title);
                query = query.Where(c => EF.Functions.Like(c.Title.ToLower(), pattern, Application.Common.SearchPattern.EscapeCharacter));
            }

            // Filter by Status (with mapping for frontend status labels)
            if (!string.IsNullOrWhiteSpace(request.Status))
            {
                var statusStr = request.Status.Trim();
                if (statusStr.Equals("Pending", StringComparison.OrdinalIgnoreCase) || statusStr.Equals("InReview", StringComparison.OrdinalIgnoreCase))
                {
                    statusStr = "InReview";
                }
                else if (statusStr.Equals("Approved", StringComparison.OrdinalIgnoreCase) || statusStr.Equals("Published", StringComparison.OrdinalIgnoreCase))
                {
                    statusStr = "Published";
                }

                if (Enum.TryParse<CourseStatus>(statusStr, true, out var statusEnum))
                {
                    // A published course whose new version waits for a review is part of the review queue too
                    query = statusEnum == CourseStatus.InReview
                        ? query.Where(c => c.Status == statusEnum || c.Versions.Any(v => v.Status == CourseVersionStatus.InReview))
                        : query.Where(c => c.Status == statusEnum);
                }
            }

            var totalItems = await query.CountAsync(cancellationToken);

            var items = await query
                .OrderByDescending(c => c.CreatedAt)
                .Skip((request.PageIndex - 1) * request.PageSize)
                .Take(request.PageSize)
                .ProjectToDto()
                .ToListAsync(cancellationToken);

            return new PagedResult<CourseDTO>
            {
                Items = items.AsReadOnly(),
                PageIndex = request.PageIndex,
                PageSize = request.PageSize,
                TotalItems = totalItems
            };
        }
    }
}
