using Domain.CourseManagement.Aggregate;
using Domain.EnrollmentManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class LessonNoteConfiguration : IEntityTypeConfiguration<LessonNote>
    {
        public void Configure(EntityTypeBuilder<LessonNote> entity)
        {
            entity.ToTable("LessonNotes");
            entity.HasKey(n => n.NoteID);
            entity.Property(n => n.NoteID).ValueGeneratedNever();
            entity.Property(n => n.Body).IsRequired().HasMaxLength(LessonNote.MaxBodyLength);

            entity.HasIndex(n => new { n.StudentID, n.CourseID, n.LessonKey });

            entity.HasOne<Domain.IdentityManagement.Aggregate.User>().WithMany().HasForeignKey(n => n.StudentID).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Course>().WithMany().HasForeignKey(n => n.CourseID).OnDelete(DeleteBehavior.Cascade);
        }
    }
}
