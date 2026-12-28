using Domain.OrderManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class RefundRequestConfiguration : IEntityTypeConfiguration<RefundRequest>
    {
        public void Configure(EntityTypeBuilder<RefundRequest> entity)
        {
            entity.ToTable("RefundRequests");
            entity.HasKey(r => r.RefundRequestID);
            entity.Property(r => r.RefundRequestID).ValueGeneratedNever();

            entity.Property(r => r.Amount).HasPrecision(18, 2);
            entity.Property(r => r.Reason).IsRequired().HasMaxLength(RefundRequest.MaxReasonLength);
            entity.Property(r => r.ResolutionNote).HasMaxLength(RefundRequest.MaxNoteLength);

            entity.HasOne(r => r.Order).WithMany().HasForeignKey(r => r.OrderID).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(r => r.Student).WithMany().HasForeignKey(r => r.StudentID).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(r => r.Course).WithMany().HasForeignKey(r => r.CourseID).OnDelete(DeleteBehavior.Restrict);

            // Approving and rejecting at the same moment: the second one gets a 409
            entity.Property(r => r.Status).IsConcurrencyToken();

            // One request per order: a refused one cannot be asked again
            entity.HasIndex(r => r.OrderID).IsUnique();

            // The admin worklist: what is still waiting (RefundStatus.Pending = 1)
            entity.HasIndex(r => r.RequestedAt).HasFilter("\"Status\" = 1");
            entity.HasIndex(r => r.Status);
        }
    }
}
