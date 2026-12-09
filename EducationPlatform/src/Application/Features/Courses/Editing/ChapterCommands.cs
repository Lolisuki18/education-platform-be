using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Mediation;

namespace Application.Features.Courses.Editing
{
    public class AddChapterCommand : IRequest<Guid>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
    }

    public class AddChapterCommandHandler : CourseEditHandler<AddChapterCommand, Guid>
    {
        public AddChapterCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Guid Apply(Course course, AddChapterCommand c) => course.AppendChapter(c.Title, c.Description).ChapterID;
    }

    public class UpdateChapterCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid ChapterID { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
    }

    public class UpdateChapterCommandHandler : CourseEditHandler<UpdateChapterCommand, Unit>
    {
        public UpdateChapterCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Unit Apply(Course course, UpdateChapterCommand c)
        {
            course.ChangeChapter(c.ChapterID, c.Title, c.Description);
            return Unit.Value;
        }
    }

    public class RemoveChapterCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid ChapterID { get; set; }
    }

    public class RemoveChapterCommandHandler : CourseEditHandler<RemoveChapterCommand, Unit>
    {
        public RemoveChapterCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser, ReleasedFileCleaner fileCleaner) : base(unitOfWork, currentUser, fileCleaner) { }

        protected override IEnumerable<string> FilesReleasedBy(Course course, RemoveChapterCommand c) =>
            WorkingLessons(course).Where(l => l.ChapterID == c.ChapterID).SelectMany(FilesOf);

        protected override Unit Apply(Course course, RemoveChapterCommand c)
        {
            course.DropChapter(c.ChapterID);
            return Unit.Value;
        }
    }

    public class ReorderChaptersCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }

        /// <summary>Every chapter of the version, in the new order.</summary>
        public List<Guid> ChapterIDs { get; set; } = new();
    }

    public class ReorderChaptersCommandHandler : CourseEditHandler<ReorderChaptersCommand, Unit>
    {
        public ReorderChaptersCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Unit Apply(Course course, ReorderChaptersCommand c)
        {
            course.ReorderChapters(c.ChapterIDs);
            return Unit.Value;
        }
    }
}
