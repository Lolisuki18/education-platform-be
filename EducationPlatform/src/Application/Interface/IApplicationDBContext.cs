using Domain.CourseManagement.Entity;
using Domain.CourseManagement.Aggregate;
using Domain.AcademicManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Domain.OrderManagement.Aggregate;
using Microsoft.EntityFrameworkCore;

namespace Application.Interface
{
    public interface IApplicationDBContext
    {
        DbSet<Course> Courses { get; }
        DbSet<Grade> Grades { get; }
        DbSet<Subject> Subjects { get; }
        DbSet<User> Users { get; }
        DbSet<Enrollment> Enrollments { get; }
        DbSet<Order> Orders { get; }
        DbSet<Coupon> Coupons { get; }
        DbSet<Bundle> Bundles { get; }
        DbSet<DuplicatePayment> DuplicatePayments { get; }
        DbSet<RefundRequest> RefundRequests { get; }
        DbSet<CourseReview> CourseReviews { get; }
        DbSet<CourseVersion> CourseVersions { get; }
        DbSet<Chapter> Chapters { get; }
        DbSet<Assignment> Assignments { get; }
        DbSet<AssignmentSubmission> AssignmentSubmissions { get; }
        DbSet<SubmissionAttachment> SubmissionAttachments { get; }
        DbSet<DeadlineReminder> DeadlineReminders { get; }
        DbSet<Certificate> Certificates { get; }
        DbSet<Domain.NotificationManagement.Aggregate.Notification> Notifications { get; }
        DbSet<WishlistItem> WishlistItems { get; }
        DbSet<LessonNote> LessonNotes { get; }
        DbSet<Domain.DiscussionManagement.Aggregate.LessonQuestion> LessonQuestions { get; }
        DbSet<Domain.DiscussionManagement.Aggregate.QuestionAnswer> QuestionAnswers { get; }

        // Add other sets as needed for queries

        Task<int> SaveChangesAsync(CancellationToken cancellationToken);
    }
}
