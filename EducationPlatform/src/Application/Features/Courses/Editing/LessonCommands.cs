using Application.Features.Courses.CreateCourse;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using FluentValidation;
using Mediation;
using Microsoft.Extensions.Options;
using Application.Options;

namespace Application.Features.Courses.Editing
{
    public class AddLessonCommand : IRequest<Guid>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid ChapterID { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Objectives { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string VideoUrl { get; set; } = string.Empty;

        /// <summary>Free to watch before buying.</summary>
        public bool IsPreview { get; set; }
    }

    public class AddLessonCommandHandler : CourseEditHandler<AddLessonCommand, Guid>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public AddLessonCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        protected override Task BeforeApplyAsync(AddLessonCommand c, CancellationToken ct) =>
            VideoOwnership.EnsureOwnAsync(_unitOfWork.GetRepository<ICourseRepository>(), c.VideoUrl, _currentUser.Id!.Value, ct);

        protected override Guid Apply(Course course, AddLessonCommand c) =>
            course.AppendLesson(c.ChapterID, c.Title, c.Objectives, c.Description, c.VideoUrl, c.IsPreview).LessonID;
    }

    public class UpdateLessonCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid LessonID { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Objectives { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string VideoUrl { get; set; } = string.Empty;

        /// <summary>Free to watch before buying; leave it out to keep it as it is.</summary>
        public bool? IsPreview { get; set; }
    }

    public class UpdateLessonCommandHandler : CourseEditHandler<UpdateLessonCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public UpdateLessonCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser, ReleasedFileCleaner fileCleaner) : base(unitOfWork, currentUser, fileCleaner)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        protected override Task BeforeApplyAsync(UpdateLessonCommand c, CancellationToken ct) =>
            VideoOwnership.EnsureOwnAsync(_unitOfWork.GetRepository<ICourseRepository>(), c.VideoUrl, _currentUser.Id!.Value, ct);

        protected override IEnumerable<string> FilesReleasedBy(Course course, UpdateLessonCommand c) =>
            WorkingLessons(course).Where(l => l.LessonID == c.LessonID).Select(l => l.VideoUrl);

        protected override Unit Apply(Course course, UpdateLessonCommand c)
        {
            course.ChangeLesson(c.LessonID, c.Title, c.Objectives, c.Description, c.VideoUrl, c.IsPreview);
            return Unit.Value;
        }
    }

    public class RemoveLessonCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid LessonID { get; set; }
    }

    public class RemoveLessonCommandHandler : CourseEditHandler<RemoveLessonCommand, Unit>
    {
        public RemoveLessonCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser, ReleasedFileCleaner fileCleaner) : base(unitOfWork, currentUser, fileCleaner) { }

        protected override IEnumerable<string> FilesReleasedBy(Course course, RemoveLessonCommand c) =>
            WorkingLessons(course).Where(l => l.LessonID == c.LessonID).SelectMany(FilesOf);

        protected override Unit Apply(Course course, RemoveLessonCommand c)
        {
            course.DropLesson(c.LessonID);
            return Unit.Value;
        }
    }

    public class ReorderLessonsCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid ChapterID { get; set; }

        /// <summary>Every lesson of the chapter, in the new order.</summary>
        public List<Guid> LessonIDs { get; set; } = new();
    }

    public class ReorderLessonsCommandHandler : CourseEditHandler<ReorderLessonsCommand, Unit>
    {
        public ReorderLessonsCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Unit Apply(Course course, ReorderLessonsCommand c)
        {
            course.ReorderLessons(c.ChapterID, c.LessonIDs);
            return Unit.Value;
        }
    }

    internal static class VideoOwnership
    {
        /// <summary>The API signs a lesson's video link, so naming somebody else's file would hand it out.</summary>
        public static async Task EnsureOwnAsync(ICourseRepository courses, string url, Guid teacherId, CancellationToken ct)
        {
            if (await courses.IsVideoOfAnotherTeacher(url, teacherId, ct))
                throw new Application.Exceptions.ForbiddenException("This video belongs to another teacher's course.");
        }
    }

    /// <summary>Video links are typed by teachers and played by students, so they follow the same rules as when a course is created.</summary>
    internal static class LessonLinkRules
    {
        public static IRuleBuilderOptions<T, string> BeAnAllowedLink<T>(this IRuleBuilder<T, string> rule, string[] allowedHosts, string what) =>
            rule.Must(url => Domain.Common.SafeUrl.IsSafe(url))
                    .WithMessage($"{what} must be a storage path or an https URL.")
                .Must(url => CreateCourseCommandValidator.IsHostAllowed(url, allowedHosts))
                    .WithMessage($"{what} points to a host that is not allowed.");
    }

    public class AddLessonCommandValidator : AbstractValidator<AddLessonCommand>
    {
        public AddLessonCommandValidator(IOptions<MediaOptions>? media = null)
        {
            var hosts = media?.Value.AllowedExternalHosts ?? Array.Empty<string>();
            RuleFor(v => v.Title).NotEmpty().MaximumLength(200);
            RuleFor(v => v.VideoUrl).NotEmpty().BeAnAllowedLink(hosts, "Lesson video URL");
        }
    }

    public class UpdateLessonCommandValidator : AbstractValidator<UpdateLessonCommand>
    {
        public UpdateLessonCommandValidator(IOptions<MediaOptions>? media = null)
        {
            var hosts = media?.Value.AllowedExternalHosts ?? Array.Empty<string>();
            RuleFor(v => v.Title).NotEmpty().MaximumLength(200);
            RuleFor(v => v.VideoUrl).NotEmpty().BeAnAllowedLink(hosts, "Lesson video URL");
        }
    }
}
