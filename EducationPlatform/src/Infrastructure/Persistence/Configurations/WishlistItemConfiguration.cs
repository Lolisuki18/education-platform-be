using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class WishlistItemConfiguration : IEntityTypeConfiguration<WishlistItem>
    {
        public void Configure(EntityTypeBuilder<WishlistItem> entity)
        {
            entity.ToTable("WishlistItems");
            entity.HasKey(w => w.WishlistItemID);
            entity.Property(w => w.WishlistItemID).ValueGeneratedNever();

            entity.HasIndex(w => new { w.StudentID, w.CourseID }).IsUnique();
            entity.HasIndex(w => new { w.StudentID, w.AddedAt });

            entity.HasOne<Domain.IdentityManagement.Aggregate.User>().WithMany().HasForeignKey(w => w.StudentID).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Course>().WithMany().HasForeignKey(w => w.CourseID).OnDelete(DeleteBehavior.Cascade);
        }
    }
}
