using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class CertificateConfiguration : IEntityTypeConfiguration<Certificate>
    {
        public void Configure(EntityTypeBuilder<Certificate> entity)
        {
            entity.HasKey(c => c.CertificateID);
            entity.Property(c => c.CertificateID).ValueGeneratedNever();

            entity.Property(c => c.Code).IsRequired().HasMaxLength(20);
            entity.HasIndex(c => c.Code).IsUnique();

            // One certificate per enrollment
            entity.HasIndex(c => c.EnrollmentID).IsUnique();

            entity.HasOne<Enrollment>().WithMany().HasForeignKey(c => c.EnrollmentID).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Domain.IdentityManagement.Aggregate.User>().WithMany().HasForeignKey(c => c.StudentID).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Course>().WithMany().HasForeignKey(c => c.CourseID).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
