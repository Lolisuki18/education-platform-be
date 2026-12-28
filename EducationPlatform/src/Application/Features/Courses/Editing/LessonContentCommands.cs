using Application.Features.Courses.CreateCourse;
using Application.Interface;
using Application.Options;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Enum;
using FluentValidation;
using Mediation;
using Microsoft.Extensions.Options;

namespace Application.Features.Courses.Editing
{
    // ----- Quizzes (the answer has the same shape as when a course is created)
    public class AddQuizCommand : IRequest<Guid>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid LessonID { get; set; }
        public string Question { get; set; } = string.Empty;
        public string? Note { get; set; }
        public CreateQuizAnswerCommandDto Answer { get; set; } = new();
    }

    public class AddQuizCommandHandler : CourseEditHandler<AddQuizCommand, Guid>
    {
        public AddQuizCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Guid Apply(Course course, AddQuizCommand c) =>
            course.AppendQuiz(c.LessonID, c.Question, c.Note, (QuizType)c.Answer.Type, c.Answer.CorrectAnswers, c.Answer.Options, c.Answer.TrueOrFalse).QuizID;
    }

    public class UpdateQuizCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid QuizID { get; set; }
        public string Question { get; set; } = string.Empty;
        public string? Note { get; set; }
        public CreateQuizAnswerCommandDto Answer { get; set; } = new();
    }

    public class UpdateQuizCommandHandler : CourseEditHandler<UpdateQuizCommand, Unit>
    {
        public UpdateQuizCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Unit Apply(Course course, UpdateQuizCommand c)
        {
            course.ChangeQuiz(c.QuizID, c.Question, c.Note, (QuizType)c.Answer.Type, c.Answer.CorrectAnswers, c.Answer.Options, c.Answer.TrueOrFalse);
            return Unit.Value;
        }
    }

    public class RemoveQuizCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid QuizID { get; set; }
    }

    public class RemoveQuizCommandHandler : CourseEditHandler<RemoveQuizCommand, Unit>
    {
        public RemoveQuizCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Unit Apply(Course course, RemoveQuizCommand c)
        {
            course.DropQuiz(c.QuizID);
            return Unit.Value;
        }
    }

    // ----- Materials
    public class AddMaterialCommand : IRequest<Guid>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid LessonID { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public MaterialType Type { get; set; }
    }

    public class AddMaterialCommandHandler : CourseEditHandler<AddMaterialCommand, Guid>
    {
        public AddMaterialCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Guid Apply(Course course, AddMaterialCommand c) =>
            course.AppendMaterial(c.LessonID, c.Name, c.Description, c.Url, c.Type).MaterialID;
    }

    public class UpdateMaterialCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid MaterialID { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public MaterialType Type { get; set; }
    }

    public class UpdateMaterialCommandHandler : CourseEditHandler<UpdateMaterialCommand, Unit>
    {
        public UpdateMaterialCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser, ReleasedFileCleaner fileCleaner) : base(unitOfWork, currentUser, fileCleaner) { }

        protected override IEnumerable<string> FilesReleasedBy(Course course, UpdateMaterialCommand c) =>
            WorkingLessons(course).SelectMany(l => l.Materials).Where(m => m.MaterialID == c.MaterialID).Select(m => m.Url);

        protected override Unit Apply(Course course, UpdateMaterialCommand c)
        {
            course.ChangeMaterial(c.MaterialID, c.Name, c.Description, c.Url, c.Type);
            return Unit.Value;
        }
    }

    public class RemoveMaterialCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid MaterialID { get; set; }
    }

    public class RemoveMaterialCommandHandler : CourseEditHandler<RemoveMaterialCommand, Unit>
    {
        public RemoveMaterialCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser, ReleasedFileCleaner fileCleaner) : base(unitOfWork, currentUser, fileCleaner) { }

        protected override IEnumerable<string> FilesReleasedBy(Course course, RemoveMaterialCommand c) =>
            WorkingLessons(course).SelectMany(l => l.Materials).Where(m => m.MaterialID == c.MaterialID).Select(m => m.Url);

        protected override Unit Apply(Course course, RemoveMaterialCommand c)
        {
            course.DropMaterial(c.MaterialID);
            return Unit.Value;
        }
    }

    public class AddMaterialCommandValidator : AbstractValidator<AddMaterialCommand>
    {
        public AddMaterialCommandValidator(IOptions<MediaOptions>? media = null)
        {
            var hosts = media?.Value.AllowedExternalHosts ?? Array.Empty<string>();
            RuleFor(v => v.Name).NotEmpty().MaximumLength(200);
            RuleFor(v => v.Url).NotEmpty().BeAnAllowedLink(hosts, "Material URL");
        }
    }

    public class UpdateMaterialCommandValidator : AbstractValidator<UpdateMaterialCommand>
    {
        public UpdateMaterialCommandValidator(IOptions<MediaOptions>? media = null)
        {
            var hosts = media?.Value.AllowedExternalHosts ?? Array.Empty<string>();
            RuleFor(v => v.Name).NotEmpty().MaximumLength(200);
            RuleFor(v => v.Url).NotEmpty().BeAnAllowedLink(hosts, "Material URL");
        }
    }

    // ----- Assignments
    public class AddAssignmentCommand : IRequest<Guid>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid LessonID { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int MaxScore { get; set; }
        public int? DueDays { get; set; }
    }

    public class AddAssignmentCommandHandler : CourseEditHandler<AddAssignmentCommand, Guid>
    {
        public AddAssignmentCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Guid Apply(Course course, AddAssignmentCommand c) =>
            course.AppendAssignment(c.LessonID, c.Title, c.Description, c.MaxScore, c.DueDays).AssignmentID;
    }

    public class UpdateAssignmentCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid AssignmentID { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int MaxScore { get; set; }
        public int? DueDays { get; set; }
    }

    public class UpdateAssignmentCommandHandler : CourseEditHandler<UpdateAssignmentCommand, Unit>
    {
        public UpdateAssignmentCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Unit Apply(Course course, UpdateAssignmentCommand c)
        {
            course.ChangeAssignment(c.AssignmentID, c.Title, c.Description, c.MaxScore, c.DueDays);
            return Unit.Value;
        }
    }

    public class RemoveAssignmentCommand : IRequest<Unit>, ICourseEdit
    {
        public Guid CourseID { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int? ExpectedRevision { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public int Revision { get; set; }
        public Guid AssignmentID { get; set; }
    }

    public class RemoveAssignmentCommandHandler : CourseEditHandler<RemoveAssignmentCommand, Unit>
    {
        public RemoveAssignmentCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser) : base(unitOfWork, currentUser) { }

        protected override Unit Apply(Course course, RemoveAssignmentCommand c)
        {
            course.DropAssignment(c.AssignmentID);
            return Unit.Value;
        }
    }
}
