using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.DiscussionManagement.Aggregate;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Discussions
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum QuestionModeration
    {
        /// <summary>The teacher, or the student who asked, takes the question down.</summary>
        Hide = 1,

        /// <summary>The teacher puts a taken-down question back.</summary>
        Restore = 2
    }

    public class ModerateQuestionCommand : IRequest<Unit>
    {
        public Guid QuestionID { get; set; }
        public QuestionModeration Action { get; set; }
    }

    public class ModerateQuestionCommandHandler : IRequestHandler<ModerateQuestionCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;
        private readonly TimeProvider _time;

        public ModerateQuestionCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser, TimeProvider time)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
            _time = time;
        }

        public async Task<Unit> Handle(ModerateQuestionCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var userId = _currentUser.Id.Value;

            var question = await _unitOfWork.GetRepository<ILessonQuestionRepository>().GetByIdAsync(request.QuestionID, ct)
                ?? throw new NotFoundException("Question not found");
            var teacherId = await _db.Courses.AsNoTracking().Where(c => c.CourseID == question.CourseID).Select(c => c.TeacherID).FirstAsync(ct);
            var isTeacher = userId == teacherId;

            if (request.Action == QuestionModeration.Restore)
            {
                if (!isTeacher)
                    throw new ForbiddenException("Only the teacher can put a question back");
                question.Restore();
            }
            else
            {
                if (!isTeacher && userId != question.StudentID)
                    throw new ForbiddenException("Only the teacher or the student who asked can take a question down");
                question.Hide(_time.GetUtcNow().UtcDateTime);
            }

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(userId.ToString());
            return Unit.Value;
        }
    }

    public class SetBestAnswerCommand : IRequest<Unit>
    {
        public Guid QuestionID { get; set; }

        /// <summary>The answer that solved it; null clears the choice.</summary>
        public Guid? AnswerID { get; set; }
    }

    public class SetBestAnswerCommandHandler : IRequestHandler<SetBestAnswerCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public SetBestAnswerCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<Unit> Handle(SetBestAnswerCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var userId = _currentUser.Id.Value;

            var question = await _unitOfWork.GetRepository<ILessonQuestionRepository>().GetByIdAsync(request.QuestionID, ct)
                ?? throw new NotFoundException("Question not found");
            var teacherId = await _db.Courses.AsNoTracking().Where(c => c.CourseID == question.CourseID).Select(c => c.TeacherID).FirstAsync(ct);
            if (userId != teacherId && userId != question.StudentID)
                throw new ForbiddenException("Only the teacher or the student who asked can choose the best answer");

            if (request.AnswerID.HasValue
                && !await _db.QuestionAnswers.AsNoTracking().AnyAsync(a => a.AnswerID == request.AnswerID.Value && a.QuestionID == question.QuestionID, ct))
                throw new NotFoundException("Answer not found under this question");

            question.SetBestAnswer(request.AnswerID);
            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(userId.ToString());
            return Unit.Value;
        }
    }
}
