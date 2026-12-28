using Domain.Common.Interfaces;

namespace Domain.EnrollmentManagement.Aggregate
{
    public interface IEnrollmentRepository :
        IGenericRepository<Enrollment>
    {
        // Get all enrollments for a student
        Task<IEnumerable<Enrollment>> GetStudentEnrollments(Guid studentId, int pageIndex = 1, int pageSize = 10, CancellationToken cancellationToken = default);

        /// <summary>How many enrollments the student has (the total behind the pages of <see cref="GetStudentEnrollments"/>).</summary>
        Task<int> CountStudentEnrollments(Guid studentId, CancellationToken cancellationToken = default);

        // Cheap existence check, not limited by paging
        Task<bool> IsStudentEnrolled(Guid studentId, Guid courseId, CancellationToken cancellationToken = default);

        // Get detailed enrollment with course, chapters, lessons, progress, quizzes
        Task<Enrollment?> GetEnrollmentDetailByID(Guid enrollmentId, CancellationToken cancellationToken = default);

        Task<List<Guid>> GetEnrolledStudentIdsByCourseId(
            Guid courseId,
            CancellationToken cancellationToken = default);

        /// <summary>Students who started learning and are still on a version other than <paramref name="currentVersionId"/>.</summary>
        Task<List<Guid>> GetStudentsStillOnOlderVersion(Guid courseId, Guid currentVersionId, CancellationToken cancellationToken = default);

        // Get student statistics across enrollments
        Task<Enrollment?> GetEnrollmentStatistic(Guid enrollmentId, CancellationToken cancellationToken = default);


        /// <summary>What <see cref="MigrateToLiveVersion"/> would do to the student's progress, without doing it.</summary>
        Task<Domain.EnrollmentManagement.ValueObject.UpgradePreview> PreviewUpgrade(Guid enrollmentId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Moves the enrollment to the version of its course that is on sale, keeping the progress on what both versions have.
        /// Must run inside a transaction (it locks the enrollment).
        /// </summary>
        Task MigrateToLiveVersion(Guid enrollmentId, CancellationToken cancellationToken = default);

        // Upsert lesson progress (handles chapters internally)
        Task UpsertLessonProgress(Guid enrollmentId, Guid chapterId, Guid lessonId, bool isCompleted, int? positionSeconds = null, CancellationToken cancellationToken = default);

        // Upsert quiz progress (handles chapters/lessons internally)
        Task<(bool isCorrect, List<string> correctAnswers, string explanation)> UpsertQuizProgress(
            Guid enrollmentId,
            Guid chapterId,
            Guid lessonId,
            Guid quizId,
            List<string> submittedAnswers,
            CancellationToken cancellationToken = default);

        Task<(
            int Total,
            int Completed,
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

        Task<List<(Guid CourseId, string CourseName, decimal EnrollmentCount)>>
        GetTopCoursesByEnrollment(
            DateTime? from,
            DateTime? to,
            Guid? gradeId,
            Guid? subjectId,
            int top,
            CancellationToken cancellationToken = default);

        Task<List<(Guid SubjectId, string SubjectName, decimal EnrollmentCount)>>
        GetTopSubjectsByEnrollment(
            DateTime? from,
            DateTime? to,
            Guid? gradeId,
            int top,
            CancellationToken cancellationToken = default);

        Task<List<(Guid GradeId, string GradeName, decimal EnrollmentCount)>>
        GetTopGradesByEnrollment(
            DateTime? from,
            DateTime? to,
            Guid? subjectId,
            int top,
            CancellationToken cancellationToken = default);
    }
}
