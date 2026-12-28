using Domain.EnrollmentManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class SubmissionAttachmentConfiguration : IEntityTypeConfiguration<SubmissionAttachment>
    {
        public void Configure(EntityTypeBuilder<SubmissionAttachment> entity)
        {
            entity.ToTable("SubmissionAttachments");
            entity.HasKey(a => a.SubmissionID);
            entity.Property(a => a.SubmissionID).ValueGeneratedNever();
            entity.Property(a => a.Data).IsRequired();
            entity.HasOne<AssignmentSubmission>().WithOne().HasForeignKey<SubmissionAttachment>(a => a.SubmissionID).OnDelete(DeleteBehavior.Cascade);
        }
    }
}
