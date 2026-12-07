using Application.Common;
using Application.Exceptions;
using Application.Interface;
using Application.Mapping;
using Application.Results;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.StudentReview.Queries
{
    public class GetCourseReviewsQuery : IRequest<PagedResult<CourseReviewDTO>>
    {
        public Guid CourseId { get; set; }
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

    /// <summary>Numbered pages (with the total). Reads only the columns of the DTO, not the course and the student of every review.</summary>
    public class GetCourseReviewsQueryHandler : IRequestHandler<GetCourseReviewsQuery, PagedResult<CourseReviewDTO>>
    {
        private readonly IApplicationDBContext _context;

        public GetCourseReviewsQueryHandler(IApplicationDBContext context)
        {
            _context = context;
        }

        public async Task<PagedResult<CourseReviewDTO>> Handle(GetCourseReviewsQuery request, CancellationToken cancellationToken)
        {
            if (!await _context.Courses.AsNoTracking().AnyAsync(c => c.CourseID == request.CourseId, cancellationToken))
                throw new NotFoundException("Course not found.");

            var reviews = _context.CourseReviews
                .AsNoTracking()
                .Where(r => r.CourseID == request.CourseId && r.DeleteAt == null);

            var total = await reviews.CountAsync(cancellationToken);

            var items = await reviews
                .OrderByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.Id)
                .Skip((request.PageIndex - 1) * request.PageSize)
                .Take(request.PageSize)
                .ProjectToDto()
                .ToListAsync(cancellationToken);

            return new PagedResult<CourseReviewDTO>
            {
                Items = items.AsReadOnly(),
                PageIndex = request.PageIndex,
                PageSize = request.PageSize,
                TotalItems = total
            };
        }
    }

    /// <summary>The same list read with a cursor: no total and no page number, so it stays cheap and stable however long the list grows.</summary>
    public class GetCourseReviewsFeedQuery : IRequest<CursorPage<CourseReviewDTO>>
    {
        public Guid CourseId { get; set; }

        /// <summary>The <c>nextCursor</c> of the previous page; empty for the first page.</summary>
        public string? Cursor { get; set; }

        private int _limit = Application.Common.Paging.DefaultPageSize;
        public int Limit
        {
            get => _limit;
            set => _limit = Application.Common.Paging.NormalizePageSize(value);
        }
    }

    public class GetCourseReviewsFeedQueryHandler : IRequestHandler<GetCourseReviewsFeedQuery, CursorPage<CourseReviewDTO>>
    {
        private readonly IApplicationDBContext _context;

        public GetCourseReviewsFeedQueryHandler(IApplicationDBContext context)
        {
            _context = context;
        }

        public async Task<CursorPage<CourseReviewDTO>> Handle(GetCourseReviewsFeedQuery request, CancellationToken cancellationToken)
        {
            if (!string.IsNullOrWhiteSpace(request.Cursor) && !Application.Common.Cursor.TryDecode(request.Cursor, out _))
                throw new BadRequestException("The cursor is not valid. Use the nextCursor of the previous page.");

            if (!await _context.Courses.AsNoTracking().AnyAsync(c => c.CourseID == request.CourseId, cancellationToken))
                throw new NotFoundException("Course not found.");

            var reviews = _context.CourseReviews
                .AsNoTracking()
                .Where(r => r.CourseID == request.CourseId && r.DeleteAt == null);

            if (Application.Common.Cursor.TryDecode(request.Cursor, out var after))
            {
                // Strictly after the last row the client has seen, in (CreatedAt, Id) descending order
                reviews = reviews.Where(r => r.CreatedAt < after.At || (r.CreatedAt == after.At && r.Id.CompareTo(after.Id) < 0));
            }

            // One extra row tells whether there is a next page without counting the whole list
            var rows = await reviews
                .OrderByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.Id)
                .Take(request.Limit + 1)
                .ProjectToDto()
                .ToListAsync(cancellationToken);

            var hasMore = rows.Count > request.Limit;
            var page = hasMore ? rows.Take(request.Limit).ToList() : rows;

            return new CursorPage<CourseReviewDTO>
            {
                Items = page.AsReadOnly(),
                NextCursor = hasMore ? new Application.Common.Cursor(page[^1].CreatedAt, page[^1].CourseReviewID).Encode() : null
            };
        }
    }
}
