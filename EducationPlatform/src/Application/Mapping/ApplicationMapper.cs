using Application.Results;
using Domain.AcademicManagement.Aggregate;
using Domain.AcademicManagement.Entity;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.CourseManagement.ValueObject;
using Domain.EnrollmentManagement.Aggregate;
using Domain.EnrollmentManagement.Entity;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Aggregate;
using Riok.Mapperly.Abstractions;

namespace Application.Mapping
{
    /// <summary>
    /// Entity -> DTO mappings, generated at compile time (Mapperly). A property that exists on the DTO but cannot be
    /// filled from the entity is a build error, so a renamed property never silently turns into a default value the
    /// way a reflection-based mapper allows. A navigation the query did not load maps to null instead of throwing.
    /// </summary>
    [Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
    public static partial class ApplicationMapper
    {
        // ----- Identity / Academic / Orders -----
        public static partial UserDTO? ToDto(User? source);
        public static partial SubjectDTO? ToDto(Subject? source);
        public static partial GradeDTO? ToDto(Grade? source);
        public static partial DefaultLessonDTO? ToDto(DefaultLesson? source);
        public static partial OrderDTO? ToDto(Order? source);

        [MapProperty(nameof(Coupon.CouponID), nameof(CouponDTO.Id))]
        public static partial CouponDTO? ToDto(Coupon? source);

        // ----- Courses -----
        public static partial PolicyRuleDTO? ToDto(PolicyRule? source);
        public static partial PolicyDTO? ToDto(Policy? source);
        public static partial ViolatedPolicyDTO? ToDto(ViolatedPolicy? source);
        public static partial QuizAnswerDTO? ToDto(QuizAnswer? source);
        public static partial QuizDTO? ToDto(Quiz? source);
        public static partial AssignmentDTO? ToDto(Assignment? source);
        public static partial MaterialDTO? ToDto(Material? source);
        [MapperIgnoreTarget(nameof(LessonDTO.AdminNote))]
        [MapperIgnoreTarget(nameof(LessonDTO.IsViolated))]
        [MapperIgnoreTarget(nameof(LessonDTO.CourseID))]
        public static partial LessonDTO? ToDto(Lesson? source);
        public static partial ChapterDTO? ToDto(Chapter? source);

        [MapProperty("Price.Amount", nameof(CourseDTO.Price))]
        public static partial CourseDTO? ToDto(Course? source);

        [MapProperty("Price.Amount", nameof(CourseDetailDTO.Price))]
        public static partial CourseDetailDTO? ToDetailDto(Course? source);

        [MapProperty(nameof(CourseReview.Id), nameof(CourseReviewDTO.CourseReviewID))]
        [MapProperty("Course.Title", nameof(CourseReviewDTO.CourseName))]
        [MapProperty("Student.Name", nameof(CourseReviewDTO.Reviewer))]
        public static partial CourseReviewDTO? ToDto(CourseReview? source);

        [MapProperty("Course.Title", nameof(ComplaintDTO.CourseTitle))]
        [MapProperty("Course.Teacher.Name", nameof(ComplaintDTO.TeacherName))]
        [MapProperty("User.Name", nameof(ComplaintDTO.StudentName))]
        public static partial ComplaintDTO? ToDto(Complaint? source);

        public static partial ComplaintDetailDTO? ToDetailDto(Complaint? source);

        // ----- Database-side projections: the mapping becomes part of the SQL SELECT, so only the columns the DTO needs
        // are read (and no entity is tracked) -----
        public static partial IQueryable<CourseDTO> ProjectToDto(this IQueryable<Course> source);

        public static partial IQueryable<GradeDTO> ProjectToDto(this IQueryable<Grade> source);

        public static partial IQueryable<SubjectDTO> ProjectToDto(this IQueryable<Subject> source);

        public static partial IQueryable<CourseReviewDTO> ProjectToDto(this IQueryable<CourseReview> source);

        // ----- Enrollments -----
        public static partial QuizProgressDTO? ToDto(QuizProgress? source);
        [MapperIgnoreTarget(nameof(LessonProgressDTO.CourseProgressID))]
        public static partial LessonProgressDTO? ToDto(LessonProgress? source);
        [MapPropertyFromSource(nameof(ChapterProgressDTO.CompletionRate), Use = nameof(ChapterCompletionRate))]
        public static partial ChapterProgressDTO? ToDto(ChapterProgress? source);

        /// <summary>Share of the chapter's lessons that are completed, 0-100 with two decimals (same scale as the course's rate).</summary>
        private static decimal ChapterCompletionRate(ChapterProgress source)
        {
            var lessons = source.LessonProgresses;
            return lessons.Count == 0 ? 0 : Math.Round((decimal)lessons.Count(l => l.IsCompleted) * 100 / lessons.Count, 2);
        }
        public static partial CourseProgressDTO? ToDto(CourseProgress? source);
        public static partial EnrollmentDTO? ToDto(Enrollment? source);
        public static partial EnrollmentDetailDTO? ToDetailDto(Enrollment? source);
    }
}
