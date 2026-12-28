using Domain.EnrollmentManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class DeadlineReminderConfiguration : IEntityTypeConfiguration<DeadlineReminder>
    {
        public void Configure(EntityTypeBuilder<DeadlineReminder> entity)
        {
            entity.ToTable("DeadlineReminders");
            entity.HasKey(r => new { r.EnrollmentID, r.AssignmentID });
            entity.HasOne<Enrollment>().WithMany().HasForeignKey(r => r.EnrollmentID).OnDelete(DeleteBehavior.Cascade);
        }
    }
}
