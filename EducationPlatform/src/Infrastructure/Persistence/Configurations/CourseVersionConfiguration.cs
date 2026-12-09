using Domain.CourseManagement.Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    /// <summary>Table mapping of CourseVersion (Internal Entity of Course).</summary>
    public class CourseVersionConfiguration : IEntityTypeConfiguration<CourseVersion>
    {
        public void Configure(EntityTypeBuilder<CourseVersion> entity)
        {
            entity.HasKey(v => v.CourseVersionID);

            // Ids are chosen by the domain, so a new child added to a tracked parent is inserted, not mistaken for an existing row
            entity.Property(v => v.CourseVersionID).ValueGeneratedNever();

            entity.Property(v => v.CourseID).IsRequired();
            entity.Property(v => v.Number).IsRequired();
            entity.Property(v => v.Status).IsRequired();
            entity.Property(v => v.AdminNote);
            entity.Property(v => v.CreatedAt).IsRequired();
            entity.Property(v => v.SubmittedAt);
            entity.Property(v => v.RejectedAt);
            entity.Property(v => v.PublishedAt);
            entity.Property(v => v.Revision).IsRequired().HasDefaultValue(0).IsConcurrencyToken();

            entity.HasIndex(v => new { v.CourseID, v.Number })
                  .IsUnique();

            // A course has at most one published version (the one new students get) ...
            entity.HasIndex(v => new { v.CourseID, v.Status })
                  .IsUnique()
                  .HasDatabaseName("IX_CourseVersions_CourseID_Published")
                  .HasFilter("\"Status\" = 3");

            // ... and at most one version that is still on its way there (draft, in review, or rejected before it ever went live)
            entity.HasIndex(v => v.CourseID)
                  .IsUnique()
                  .HasDatabaseName("IX_CourseVersions_CourseID_Open")
                  .HasFilter("\"Status\" IN (1, 4) OR (\"Status\" = 2 AND \"PublishedAt\" IS NULL)");
        }
    }
}
