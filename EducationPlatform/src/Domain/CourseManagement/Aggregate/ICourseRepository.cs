using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Enum;
using Domain.IdentityManagement.ValueObject;
using Domain.IdentityManagement.Enum;
using Domain.Common.Interfaces;

namespace Domain.CourseManagement.Aggregate
{
    public interface ICourseRepository : IGenericRepository<Course>
    {
        /// <summary>
        /// Records an announcement at <paramref name="now"/> unless the previous one was after <paramref name="notBefore"/>. One atomic
        /// statement, so two requests at the same moment cannot both pass. Returns false when it is too soon.
        /// </summary>
        Task<bool> TryRegisterAnnouncementAsync(Guid courseId, DateTime now, DateTime notBefore, CancellationToken cancellationToken = default);

        Task<IEnumerable<Course>> GetAllCourses(
            string? title,
            decimal? price,
            string? teacherName,
            string? gradeName,
            string? subjectName,
            int pageIndex,
            int pageSize,
            Guid? teacherId,
            Role? callerRole,
            CancellationToken cancellationToken = default);

        /// <summary>Whether a course already uses this slug (slugs are unique).</summary>
        Task<bool> SlugExistsAsync(
            string slug,
            CancellationToken cancellationToken = default);

        /// <summary>Whether the teacher still has a course that students can buy.</summary>
        Task<bool> HasPublishedCourseAsync(
            Guid teacherId,
            CancellationToken cancellationToken = default);

        Task<Course?> GetCourseMetadataByID(
            Guid courseId,
            CancellationToken cancellationToken = default);

        Task<Course?> GetCourseDetailByID(
            Guid courseId,
            CancellationToken cancellationToken = default);


        /// <summary>The course with its versions and all its content, tracked so that what the teacher changes is saved as a whole.</summary>
        Task<Course?> GetCourseForEditing(
            Guid courseId,
            CancellationToken cancellationToken = default);

        /// <summary>True while a lesson video, a material or a course thumbnail still points at this file.</summary>
        Task<bool> IsFileInUse(string url, CancellationToken cancellationToken = default);

        /// <summary>True when a lesson of another teacher already uses this stored video (by file name, however the link is spelled).</summary>
        Task<bool> IsVideoOfAnotherTeacher(string url, Guid teacherId, CancellationToken cancellationToken = default);

        /// <summary>The course with its versions, chapters and violated policies, tracked so that a review is saved as a whole.</summary>
        Task<Course?> GetCourseForReview(
            Guid courseId,
            CancellationToken cancellationToken = default);

        Task ReplaceViolatedPolicies(
            Guid courseId,
            IEnumerable<ViolatedPolicy> newViolatedPolicies,
            CancellationToken cancellationToken = default);

        void AddChapters(
            IEnumerable<Chapter> chapters);

        void AddLessons(
            IEnumerable<Lesson> lessons);

        void AddQuizzes(
            IEnumerable<Quiz> quizzes);

        void AddAssignments(
            IEnumerable<Assignment> assignments);

        void AddMaterials(
            IEnumerable<Material> materials);


        Task<(
            int InReview,
            int Rejected,
            int Published,
            Dictionary<string, int> GradeCounts,
            Dictionary<string, int> SubjectCounts
        )> Summary(
            DateTime? from,
            DateTime? to,
            CancellationToken cancellationToken = default);

        Task<Dictionary<string, List<(string Label, decimal Value)>>> AnalyticsGrowth(
            DateTime? from,
            DateTime? to,
            string groupBy,
            Guid? gradeId,
            Guid? subjectId,
            CancellationToken cancellationToken = default);
    }
}
