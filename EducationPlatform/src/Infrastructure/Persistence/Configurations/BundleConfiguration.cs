using Domain.OrderManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class BundleConfiguration : IEntityTypeConfiguration<Bundle>
    {
        public void Configure(EntityTypeBuilder<Bundle> entity)
        {
            entity.ToTable("Bundles");
            entity.HasKey(b => b.BundleID);
            entity.Property(b => b.BundleID).ValueGeneratedNever();
            entity.Property(b => b.Title).IsRequired().HasMaxLength(200);
            entity.Property(b => b.Price).HasPrecision(18, 2);
            entity.Property(b => b.CourseIds).HasColumnType("uuid[]");
            entity.HasIndex(b => b.TeacherID);
            entity.HasOne<Domain.IdentityManagement.Aggregate.User>().WithMany().HasForeignKey(b => b.TeacherID).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
