using Domain.OrderManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class DuplicatePaymentConfiguration : IEntityTypeConfiguration<DuplicatePayment>
    {
        public void Configure(EntityTypeBuilder<DuplicatePayment> entity)
        {
            entity.ToTable("DuplicatePayments");
            entity.HasKey(d => d.DuplicatePaymentID);

            entity.Property(d => d.Amount).HasPrecision(18, 2);
            entity.Property(d => d.ResolutionNote).HasMaxLength(DuplicatePayment.MaxNoteLength);

            entity.HasOne(d => d.Order).WithMany().HasForeignKey(d => d.OrderID).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(d => d.Student).WithMany().HasForeignKey(d => d.StudentID).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(d => d.Course).WithMany().HasForeignKey(d => d.CourseID).OnDelete(DeleteBehavior.Restrict);

            // One record per order, however often the payment is replayed
            entity.HasIndex(d => d.OrderID).IsUnique();

            // The admin worklist: what is still open, oldest first
            entity.HasIndex(d => d.DetectedAt).HasFilter("\"Status\" = 1");
            entity.HasIndex(d => d.Status);
        }
    }
}
