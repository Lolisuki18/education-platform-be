using Domain.CourseManagement.Aggregate;
using Domain.DiscussionManagement.Aggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations
{
    public class LessonQuestionConfiguration : IEntityTypeConfiguration<LessonQuestion>
    {
        public void Configure(EntityTypeBuilder<LessonQuestion> entity)
        {
            entity.ToTable("LessonQuestions");
            entity.HasKey(q => q.QuestionID);
            entity.Property(q => q.QuestionID).ValueGeneratedNever();
            entity.Property(q => q.Body).IsRequired().HasMaxLength(LessonQuestion.MaxBodyLength);

            // The conversation under a lesson, newest first
            entity.HasIndex(q => new { q.CourseID, q.LessonKey, q.CreatedAt });

            entity.HasOne<Course>().WithMany().HasForeignKey(q => q.CourseID).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Domain.IdentityManagement.Aggregate.User>().WithMany().HasForeignKey(q => q.StudentID).OnDelete(DeleteBehavior.Restrict);
        }
    }

    public class QuestionAnswerConfiguration : IEntityTypeConfiguration<QuestionAnswer>
    {
        public void Configure(EntityTypeBuilder<QuestionAnswer> entity)
        {
            entity.ToTable("QuestionAnswers");
            entity.HasKey(a => a.AnswerID);
            entity.Property(a => a.AnswerID).ValueGeneratedNever();
            entity.Property(a => a.Body).IsRequired().HasMaxLength(LessonQuestion.MaxBodyLength);
            entity.HasIndex(a => new { a.QuestionID, a.CreatedAt });

            entity.HasOne<LessonQuestion>().WithMany().HasForeignKey(a => a.QuestionID).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Domain.IdentityManagement.Aggregate.User>().WithMany().HasForeignKey(a => a.AuthorID).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
