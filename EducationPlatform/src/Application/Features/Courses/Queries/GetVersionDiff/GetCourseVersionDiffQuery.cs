using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Enum;
using Domain.CourseManagement.ValueObject;
using Mediation;

namespace Application.Features.Courses.Queries.GetVersionDiff
{
    /// <summary>
    /// What a version changes against another. Without ids: the version waiting for a review (or being worked on) against the one
    /// on sale, which is what a reviewer wants to see.
    /// </summary>
    public class GetCourseVersionDiffQuery : IRequest<Application.Results.CourseVersionDiffDTO>
    {
        public Guid CourseID { get; set; }
        public Guid? FromVersionID { get; set; }
        public Guid? ToVersionID { get; set; }
    }

    public class GetCourseVersionDiffQueryHandler : IRequestHandler<GetCourseVersionDiffQuery, Application.Results.CourseVersionDiffDTO>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public GetCourseVersionDiffQueryHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<Application.Results.CourseVersionDiffDTO> Handle(GetCourseVersionDiffQuery request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var course = await _unitOfWork.GetRepository<ICourseRepository>()
                .GetCourseForEditing(request.CourseID, cancellationToken);

            var isAdmin = _currentUser.Role == "Admin";
            if (course == null || (!isAdmin && course.TeacherID != _currentUser.Id.Value))
                throw new NotFoundException($"Course with ID: {request.CourseID} is not found");

            var versions = course.Versions.ToList();
            var to = request.ToVersionID.HasValue
                ? versions.FirstOrDefault(v => v.CourseVersionID == request.ToVersionID.Value)
                : versions.FirstOrDefault(v => v.Status == CourseVersionStatus.InReview) ?? course.WorkingVersion;
            if (to == null)
                throw new NotFoundException("There is no version to compare.");

            var from = request.FromVersionID.HasValue
                ? versions.FirstOrDefault(v => v.CourseVersionID == request.FromVersionID.Value)
                    ?? throw new NotFoundException($"Version {request.FromVersionID} of the course is not found")
                : course.LiveVersion;

            // The version on sale against itself, or a first version against nothing, both make sense; two equal ids do not
            if (from != null && from.CourseVersionID == to.CourseVersionID)
                throw new BadRequestException("Choose two different versions to compare.");

            var diff = CourseVersionDiff.Between(
                from?.CourseVersionID,
                from == null ? Enumerable.Empty<Domain.CourseManagement.Entity.Chapter>() : course.ChaptersOf(from.CourseVersionID),
                to.CourseVersionID,
                course.ChaptersOf(to.CourseVersionID));

            // Changes to the course's own details (title, description, picture...) wait in the version and show up first
            var details = new List<string>();
            static void Compare(List<string> lines, string what, string? now, string? next)
            {
                if (next != null && !string.Equals(now?.Trim(), next.Trim(), StringComparison.Ordinal))
                    lines.Add($"{what}: \"{now}\" -> \"{next}\"");
            }
            Compare(details, "Title", course.Title, to.PendingTitle);
            Compare(details, "Description", course.Description, to.PendingDescription);
            Compare(details, "Prerequisites", course.Prerequisites, to.PendingPrerequisites);
            Compare(details, "Learning outcomes", course.LearningOutcomes, to.PendingLearningOutcomes);
            if (to.PendingGradeID.HasValue && to.PendingGradeID != course.GradeID)
                details.Add("Grade changed");
            if (to.PendingSubjectID.HasValue && to.PendingSubjectID != course.SubjectID)
                details.Add("Subject changed");
            if (to.PendingThumbnailName != null && to.PendingThumbnailName != course.ThumbnailName)
                details.Add("Picture replaced");
            if (details.Count > 0)
                diff.Changes.Insert(0, new ContentChange(ChangeKind.Changed, "Course", course.CourseID, to.PendingTitle ?? course.Title, null, details));

            return Application.Results.CourseVersionDiffDTO.From(diff);
        }
    }
}
