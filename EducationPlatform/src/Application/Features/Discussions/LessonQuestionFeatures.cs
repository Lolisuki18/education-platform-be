using Application.Exceptions;
using Application.Interface;
using Application.Results;
using Domain.Common.Interfaces;
using Domain.DiscussionManagement.Aggregate;
using Domain.Exceptions;
using FluentValidation;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Discussions
{
    public class AnswerDTO
    {
        public Guid AnswerID { get; set; }
        public Guid AuthorID { get; set; }
        public string AuthorName { get; set; } = string.Empty;
        public bool FromTeacher { get; set; }
        public string Body { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class QuestionDTO
    {
        public Guid QuestionID { get; set; }
        public Guid StudentID { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public bool IsPrivate { get; set; }

        /// <summary>Only the teacher gets taken-down questions in the list, flagged with this.</summary>
        public bool IsHidden { get; set; }
        public Guid? BestAnswerID { get; set; }
        public List<AnswerDTO> Answers { get; set; } = new();
    }

    /// <summary>Who may talk under a lesson, and which conversation it is.</summary>
    internal static class LessonDiscussionAccess
    {
        /// <summary>
        /// The lesson as the conversation knows it (shared by every version of the course). The teacher of the course may use
        /// any lesson of it; a student only a lesson of the version they are learning from.
        /// </summary>
        public static async Task<(Guid LessonKey, bool IsTeacher, Guid TeacherID, string LessonTitle)> ResolveAsync(
            IApplicationDBContext db, Guid userId, Guid courseId, Guid lessonId, CancellationToken ct)
        {
            var teacherId = await db.Courses.AsNoTracking()
                .Where(c => c.CourseID == courseId)
                .Select(c => (Guid?)c.TeacherID)
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException($"Course with ID: {courseId} is not found");

            var lesson = await db.Chapters.AsNoTracking()
                .Where(c => db.CourseVersions.Any(v => v.CourseVersionID == c.CourseVersionID && v.CourseID == courseId))
                .SelectMany(c => c.Lessons.Where(l => l.LessonID == lessonId)
                    .Select(l => new { Key = l.SourceLessonID ?? l.LessonID, l.Title, c.CourseVersionID }))
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Lesson not found in this course");

            if (teacherId == userId)
                return (lesson.Key, true, teacherId, lesson.Title);

            var learns = await db.Enrollments.AsNoTracking()
                .AnyAsync(e => e.StudentID == userId && e.CourseID == courseId && e.CourseVersionID == lesson.CourseVersionID, ct);
            if (!learns)
                throw new ForbiddenException("Only the students of this course and its teacher can talk under its lessons");

            return (lesson.Key, false, teacherId, lesson.Title);
        }
    }

    // ---------------------------------------------------------------- a student asks

    public class AskQuestionCommand : IRequest<Guid>
    {
        public Guid CourseID { get; set; }
        public Guid LessonID { get; set; }
        public string Body { get; set; } = string.Empty;

        /// <summary>true: only the teacher and you can see it.</summary>
        public bool IsPrivate { get; set; }
    }

    public class AskQuestionCommandValidator : AbstractValidator<AskQuestionCommand>
    {
        public AskQuestionCommandValidator()
        {
            RuleFor(x => x.CourseID).NotEmpty();
            RuleFor(x => x.LessonID).NotEmpty();
            RuleFor(x => x.Body).NotEmpty().MaximumLength(LessonQuestion.MaxBodyLength);
        }
    }

    public class AskQuestionCommandHandler : IRequestHandler<AskQuestionCommand, Guid>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;
        private readonly INotificationService _notificationService;

        public AskQuestionCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser, INotificationService notificationService)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
            _notificationService = notificationService;
        }

        public async Task<Guid> Handle(AskQuestionCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var userId = _currentUser.Id.Value;

            var access = await LessonDiscussionAccess.ResolveAsync(_db, userId, request.CourseID, request.LessonID, ct);
            if (access.IsTeacher)
                throw new ForbiddenException("Questions are asked by students; the teacher answers them.");

            LessonQuestion question;
            try
            {
                question = new LessonQuestion(request.CourseID, access.LessonKey, userId, request.Body, isPrivate: request.IsPrivate);
            }
            catch (DomainException ex)
            {
                throw new BadRequestException(ex.Message);
            }
            _unitOfWork.GetRepository<ILessonQuestionRepository>().Add(question);

            await _notificationService.SendAsync(access.TeacherID.ToString(), "A student asked a question",
                $"Under the lesson \"{access.LessonTitle}\": {Shorten(question.Body)}", ct);

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(userId.ToString());
            return question.QuestionID;
        }

        internal static string Shorten(string text) => text.Length <= 120 ? text : text[..117] + "...";
    }

    // ---------------------------------------------------------------- the conversation under a lesson

    public class GetLessonQuestionsQuery : IRequest<PagedResult<QuestionDTO>>
    {
        public Guid CourseID { get; set; }
        public Guid LessonID { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class GetLessonQuestionsQueryHandler : IRequestHandler<GetLessonQuestionsQuery, PagedResult<QuestionDTO>>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetLessonQuestionsQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<PagedResult<QuestionDTO>> Handle(GetLessonQuestionsQuery request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var access = await LessonDiscussionAccess.ResolveAsync(_db, _currentUser.Id.Value, request.CourseID, request.LessonID, ct);
            var pageIndex = Application.Common.Paging.NormalizePageIndex(request.PageIndex);
            var pageSize = Application.Common.Paging.NormalizePageSize(request.PageSize);

            var me = _currentUser.Id.Value;
            var query = _db.LessonQuestions.AsNoTracking().Where(q => q.CourseID == request.CourseID && q.LessonKey == access.LessonKey);
            // The teacher sees everything (taken-down questions flagged); a student sees the visible public ones and their own
            if (!access.IsTeacher)
                query = query.Where(q => q.StudentID == me ? q.HiddenAt == null : (q.HiddenAt == null && !q.IsPrivate));
            var total = await query.CountAsync(ct);

            var questions = await query.OrderByDescending(q => q.CreatedAt).ThenBy(q => q.QuestionID)
                .Skip((pageIndex - 1) * pageSize).Take(pageSize)
                .Select(q => new QuestionDTO
                {
                    QuestionID = q.QuestionID,
                    StudentID = q.StudentID,
                    StudentName = _db.Users.Where(u => u.UserID == q.StudentID).Select(u => u.Name).FirstOrDefault() ?? string.Empty,
                    Body = q.Body,
                    CreatedAt = q.CreatedAt,
                    IsPrivate = q.IsPrivate,
                    IsHidden = q.HiddenAt != null,
                    BestAnswerID = q.BestAnswerID
                })
                .ToListAsync(ct);

            var ids = questions.Select(q => q.QuestionID).ToList();
            var answers = await _db.QuestionAnswers.AsNoTracking()
                .Where(a => ids.Contains(a.QuestionID))
                .OrderBy(a => a.CreatedAt)
                .Select(a => new
                {
                    a.QuestionID,
                    Dto = new AnswerDTO
                    {
                        AnswerID = a.AnswerID,
                        AuthorID = a.AuthorID,
                        AuthorName = _db.Users.Where(u => u.UserID == a.AuthorID).Select(u => u.Name).FirstOrDefault() ?? string.Empty,
                        FromTeacher = a.FromTeacher,
                        Body = a.Body,
                        CreatedAt = a.CreatedAt
                    }
                })
                .ToListAsync(ct);

            foreach (var question in questions)
                question.Answers = answers.Where(a => a.QuestionID == question.QuestionID).Select(a => a.Dto).ToList();

            return new PagedResult<QuestionDTO> { Items = questions, PageIndex = pageIndex, PageSize = pageSize, TotalItems = total };
        }
    }

    // ---------------------------------------------------------------- a reply

    public class ReplyToQuestionCommand : IRequest<Guid>
    {
        public Guid QuestionID { get; set; }
        public string Body { get; set; } = string.Empty;
    }

    public class ReplyToQuestionCommandValidator : AbstractValidator<ReplyToQuestionCommand>
    {
        public ReplyToQuestionCommandValidator()
        {
            RuleFor(x => x.QuestionID).NotEmpty();
            RuleFor(x => x.Body).NotEmpty().MaximumLength(LessonQuestion.MaxBodyLength);
        }
    }

    public class ReplyToQuestionCommandHandler : IRequestHandler<ReplyToQuestionCommand, Guid>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;
        private readonly INotificationService _notificationService;

        public ReplyToQuestionCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser, INotificationService notificationService)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
            _notificationService = notificationService;
        }

        public async Task<Guid> Handle(ReplyToQuestionCommand request, CancellationToken ct)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");
            var userId = _currentUser.Id.Value;

            var repository = _unitOfWork.GetRepository<ILessonQuestionRepository>();
            var question = await repository.GetByIdAsync(request.QuestionID, ct)
                ?? throw new NotFoundException("Question not found");

            var teacherId = await _db.Courses.AsNoTracking()
                .Where(c => c.CourseID == question.CourseID).Select(c => c.TeacherID).FirstAsync(ct);

            // The teacher of the course answers; the student who asked may follow up. Nobody else.
            var fromTeacher = userId == teacherId;
            if (!fromTeacher && userId != question.StudentID)
                throw new ForbiddenException("Only the teacher of the course and the student who asked can reply");

            QuestionAnswer answer;
            try
            {
                answer = question.Reply(userId, fromTeacher, request.Body);
            }
            catch (DomainException ex)
            {
                throw new BadRequestException(ex.Message);
            }
            repository.AddAnswer(answer);

            await _notificationService.SendAsync(
                (fromTeacher ? question.StudentID : teacherId).ToString(),
                fromTeacher ? "Your question was answered" : "A student replied to your answer",
                AskQuestionCommandHandler.Shorten(answer.Body), ct);

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(userId.ToString());
            return answer.AnswerID;
        }
    }
}
