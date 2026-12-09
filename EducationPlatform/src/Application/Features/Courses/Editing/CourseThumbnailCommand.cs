using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Mediation;

namespace Application.Features.Courses.Editing
{
    /// <summary>A new picture for the course. Like the other details, it can only change before the course has been published.</summary>
    public class ChangeCourseThumbnailCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Stream? FileStream { get; set; }
        public string? FileExtension { get; set; }

        /// <summary>Where the picture was stored, once it was (used to undo it if the change cannot be saved).</summary>
        internal string? StoredName { get; set; }
    }

    public class ChangeCourseThumbnailCommandHandler : CourseEditHandler<ChangeCourseThumbnailCommand, Unit>
    {
        private readonly IStorageService _storage;

        public ChangeCourseThumbnailCommandHandler(
            IUnitOfWork unitOfWork, ICurrentUser currentUser, IStorageService storage, ReleasedFileCleaner fileCleaner)
            : base(unitOfWork, currentUser, fileCleaner)
        {
            _storage = storage;
        }

        protected override async Task BeforeApplyAsync(ChangeCourseThumbnailCommand c, CancellationToken cancellationToken)
        {
            if (c.FileStream == null || string.IsNullOrWhiteSpace(c.FileExtension))
                throw new Application.Exceptions.BadRequestException("A picture is required.");

            var length = c.FileStream.CanSeek ? c.FileStream.Length : 0;
            Application.Helpers.FileValidator.ValidateImage(c.FileStream, length, c.FileExtension);

            c.StoredName = await _storage.SaveAsync(c.FileStream, c.FileExtension.TrimStart('.'), cancellationToken);
        }

        protected override Unit Apply(Course course, ChangeCourseThumbnailCommand c)
        {
            course.ChangeThumbnail(c.StoredName!);
            return Unit.Value;
        }

        // The picture this one replaces is left without an owner once it is saved: while the course is on sale that is the
        // picture waiting in the version (the one on show stays until the version is approved)
        protected override IEnumerable<string> FilesReleasedBy(Course course, ChangeCourseThumbnailCommand c)
        {
            var replaced = course.LiveVersion != null ? course.WorkingVersion?.PendingThumbnailName : course.ThumbnailName;
            return replaced == null ? Array.Empty<string>() : new[] { replaced };
        }

        protected override async Task OnFailedAsync(ChangeCourseThumbnailCommand c)
        {
            if (c.StoredName != null)
                await _storage.DeleteAsync(c.StoredName);
        }
    }
}
