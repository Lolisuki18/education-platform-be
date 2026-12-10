using Domain.DiscussionManagement.Aggregate;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Implementation
{
    public class LessonQuestionRepository : GenericRepository<LessonQuestion>, ILessonQuestionRepository
    {
        public LessonQuestionRepository(EducationPlatformDBContext context) : base(context) { }

        public void AddAnswer(QuestionAnswer answer) => context.QuestionAnswers.Add(answer);

        public async Task DeleteAllForStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
        {
            // Replies the person wrote under other people's questions, then their questions (their replies cascade)
            await context.QuestionAnswers.Where(a => a.AuthorID == studentId).ExecuteDeleteAsync(cancellationToken);
            await context.LessonQuestions.Where(q => q.StudentID == studentId).ExecuteDeleteAsync(cancellationToken);
        }
    }
}
