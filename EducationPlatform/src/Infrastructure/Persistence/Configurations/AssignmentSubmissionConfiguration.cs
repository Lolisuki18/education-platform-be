using Domain.CourseManagement.Entity;
using Domain.EnrollmentManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class AssignmentSubmissionConfiguration : IEntityTypeConfiguration<AssignmentSubmission>
    {
        public void Configure(EntityTypeBuilder<AssignmentSubmission> entity)
        {
            entity.HasKey(s => s.SubmissionID);
            entity.Property(s => s.SubmissionID).ValueGeneratedNever();

            entity.Property(s => s.Content).IsRequired().HasMaxLength(AssignmentSubmission.MaxContentLength);
            entity.Property(s => s.Feedback).HasMaxLength(AssignmentSubmission.MaxFeedbackLength);
            entity.Ignore(s => s.IsGraded);
            entity.Property(s => s.AttachmentName).HasMaxLength(AssignmentSubmission.MaxAttachmentNameLength);

            // One answer per student per assignment: sending again replaces it
            entity.HasIndex(s => new { s.EnrollmentID, s.AssignmentID }).IsUnique();
            entity.HasIndex(s => s.AssignmentID);

            // A submission goes with the enrollment it belongs to, and with its assignment when a version no student uses is removed
            entity.HasOne<Enrollment>().WithMany().HasForeignKey(s => s.EnrollmentID).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Assignment>().WithMany().HasForeignKey(s => s.AssignmentID).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Domain.IdentityManagement.Aggregate.User>().WithMany().HasForeignKey(s => s.StudentID).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
