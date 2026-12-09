using Application.Exceptions;
using Application.Interface;
using Domain.CourseManagement.Entity;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Mediation;

namespace Application.Features.Courses.Editing
{
    /// <summary>A change to the content of a course, made by its teacher on the version being worked on.</summary>
    public interface ICourseEdit
    {
        Guid CourseID { get; set; }

        /// <summary>The revision the caller was looking at (the <c>If-Match</c> header); the change is refused if the version moved on.</summary>
        int? ExpectedRevision { get; set; }

        /// <summary>Filled in after the change is saved: the revision the version is at now (sent back as the <c>ETag</c> header).</summary>
        int Revision { get; set; }
    }

    /// <summary>
    /// Loads the course of the signed-in teacher with all its content, lets the command change it through the aggregate, and
    /// saves what changed. Somebody else's course does not exist for the caller.
    /// </summary>
    public abstract class CourseEditHandler<TCommand, TResult> : IRequestHandler<TCommand, TResult>
        where TCommand : IRequest<TResult>, ICourseEdit
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;
        private readonly ReleasedFileCleaner? _fileCleaner;

        protected CourseEditHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser, ReleasedFileCleaner? fileCleaner = null)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
            _fileCleaner = fileCleaner;
        }

        protected abstract TResult Apply(Course course, TCommand command);

        /// <summary>Asynchronous work the change needs first (storing an uploaded file); runs once the caller is known to own the course.</summary>
        protected virtual Task BeforeApplyAsync(TCommand command, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <summary>The change did not get saved: undo what <see cref="BeforeApplyAsync"/> left behind.</summary>
        protected virtual Task OnFailedAsync(TCommand command) => Task.CompletedTask;

        /// <summary>
        /// Files the change may leave without an owner (a removed lesson's video, a replaced material). Only candidates: a file
        /// that another version still uses is kept.
        /// </summary>
        protected virtual IEnumerable<string> FilesReleasedBy(Course course, TCommand command) => Array.Empty<string>();

        /// <summary>Every lesson of the version being worked on.</summary>
        protected static IEnumerable<Lesson> WorkingLessons(Course course) =>
            course.WorkingVersion == null
                ? Enumerable.Empty<Lesson>()
                : course.ChaptersOf(course.WorkingVersion.CourseVersionID).SelectMany(c => c.Lessons);

        protected static IEnumerable<string> FilesOf(Lesson lesson) =>
            new[] { lesson.VideoUrl }.Concat(lesson.Materials.Select(m => m.Url));

        public async Task<TResult> Handle(TCommand request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var course = await _unitOfWork.GetRepository<ICourseRepository>()
                .GetCourseForEditing(request.CourseID, cancellationToken);

            if (course == null || course.TeacherID != _currentUser.Id.Value)
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            if (request.ExpectedRevision.HasValue && course.WorkingVersion?.Revision != request.ExpectedRevision.Value)
                throw new ConflictException("The course was changed by someone else since you opened it. Reload it and try again.");

            await BeforeApplyAsync(request, cancellationToken);

            var released = _fileCleaner == null ? new List<string>() : FilesReleasedBy(course, request).ToList();
            TResult result;
            try
            {
                result = Apply(course, request);

                // The course was loaded with tracking: what the change did to it is saved as it is
                await _unitOfWork.BeginTransactionAsync();
                await _unitOfWork.CommitAsync(_currentUser.Id.Value.ToString());
            }
            catch
            {
                await OnFailedAsync(request);
                throw;
            }

            request.Revision = course.WorkingVersion?.Revision ?? 0;

            if (_fileCleaner != null && released.Count > 0)
                await _fileCleaner.DeleteUnusedAsync(released);

            return result;
        }
    }
}
