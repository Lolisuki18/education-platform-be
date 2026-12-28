using Application.Exceptions;
using Application.Interface;
using Domain.CourseManagement.Enum;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Courses.Queries.GetPreviewLessons
{
    public class PreviewLessonDTO
    {
        public Guid LessonID { get; set; }
        public string ChapterTitle { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        /// <summary>A signed link that expires, like the one buyers get.</summary>
        public string VideoUrl { get; set; } = string.Empty;
    }

    /// <summary>The free lessons of a course on sale: the video only, no quizzes or materials.</summary>
    public class GetPreviewLessonsQuery : IRequest<List<PreviewLessonDTO>>
    {
        public Guid CourseID { get; set; }
    }

    public class GetPreviewLessonsQueryHandler : IRequestHandler<GetPreviewLessonsQuery, List<PreviewLessonDTO>>
    {
        private readonly IApplicationDBContext _db;
        private readonly IMediaUrlSigner _signer;

        public GetPreviewLessonsQueryHandler(IApplicationDBContext db, IMediaUrlSigner signer)
        {
            _db = db;
            _signer = signer;
        }

        public async Task<List<PreviewLessonDTO>> Handle(GetPreviewLessonsQuery request, CancellationToken ct)
        {
            if (!await _db.Courses.AsNoTracking().AnyAsync(c => c.CourseID == request.CourseID && c.Status == CourseStatus.Published, ct))
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            // Only the version on sale: a draft nobody reviewed must not be watchable
            var lessons = await _db.Chapters.AsNoTracking()
                .Where(c => _db.CourseVersions.Any(v => v.CourseVersionID == c.CourseVersionID
                    && v.CourseID == request.CourseID && v.Status == CourseVersionStatus.Published))
                .OrderBy(c => c.Order)
                .SelectMany(c => c.Lessons.Where(l => l.IsPreview), (c, l) => new { ChapterOrder = c.Order, ChapterTitle = c.Title, l.Order, l.LessonID, l.Title, l.Description, l.VideoUrl })
                .ToListAsync(ct);

            return lessons.OrderBy(l => l.ChapterOrder).ThenBy(l => l.Order)
                .Select(l => new PreviewLessonDTO
                {
                    LessonID = l.LessonID,
                    ChapterTitle = l.ChapterTitle,
                    Title = l.Title,
                    Description = l.Description,
                    VideoUrl = _signer.Protect(l.VideoUrl)
                })
                .ToList();
        }
    }
}
