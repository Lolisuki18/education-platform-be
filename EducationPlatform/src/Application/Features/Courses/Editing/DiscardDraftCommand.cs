using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Mediation;

namespace Application.Features.Courses.Editing
{
    /// <summary>The teacher drops the new version they were working on. The version on sale is not touched.</summary>
    public class DiscardDraftCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
    }

    public class DiscardDraftCommandHandler : CourseEditHandler<DiscardDraftCommand, Unit>
    {
        public DiscardDraftCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser, ReleasedFileCleaner fileCleaner)
            : base(unitOfWork, currentUser, fileCleaner) { }

        protected override Unit Apply(Course course, DiscardDraftCommand c)
        {
            course.DiscardDraft();
            return Unit.Value;
        }

        // Whatever only the draft used is left without an owner (the cleaner keeps what the version on sale still shows)
        protected override IEnumerable<string> FilesReleasedBy(Course course, DiscardDraftCommand c) =>
            WorkingLessons(course).SelectMany(FilesOf)
                .Concat(course.WorkingVersion?.PendingThumbnailName is { } picture ? new[] { picture } : Array.Empty<string>())
                .ToList();
    }
}
