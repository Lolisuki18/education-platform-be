using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Configurations
{
    /// <summary>Table mapping of Violated Policy (Internal Entity).</summary>
    public class ViolatedPolicyConfiguration : IEntityTypeConfiguration<ViolatedPolicy>
    {
        public void Configure(EntityTypeBuilder<ViolatedPolicy> entity)
        {
            entity.HasKey(l => l.ViolatedPolicyID);

            // Ids are chosen by the domain, so a new child added to a tracked parent is inserted, not mistaken for an existing row
            entity.Property(l => l.ViolatedPolicyID).ValueGeneratedNever();

            entity.Property(l => l.PolicyID)
                  .IsRequired();

            entity.Property(l => l.CourseID)
                  .IsRequired();

            entity.HasOne(l => l.Policy)
                  .WithMany()
                  .HasForeignKey(q => q.PolicyID)
                  .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
