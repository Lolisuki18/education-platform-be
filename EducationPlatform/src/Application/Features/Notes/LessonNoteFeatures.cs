using Application.Exceptions;
using Application.Features.Discussions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.EnrollmentManagement.Aggregate;
using FluentValidation;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.Notes
{
    public class LessonNoteDTO
    {
        public Guid NoteID { get; set; }
        public string Body { get; set; } = string.Empty;
        public int? AtSecond { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    /// <summary>Notes are private: every handler works on the caller's own only.</summary>
    internal static class NoteAccess
    {
        public static async Task<Guid> LessonKeyAsync(IApplicationDBContext db, ICurrentUser user, Guid courseId, Guid lessonId, CancellationToken ct)
        {
            if (!user.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            // Same rule as the lesson's discussion: a lesson of the version the student learns from
            var access = await LessonDiscussionAccess.ResolveAsync(db, user.Id.Value, courseId, lessonId, ct);
            if (access.IsTeacher)
                throw new ForbiddenException("Notes are for students of the course.");
            return access.LessonKey;
        }

        public static async Task<LessonNote> OwnAsync(ILessonNoteRepository notes, ICurrentUser user, Guid noteId, CancellationToken ct)
        {
            var note = await notes.GetByIdAsync(noteId, ct);
            if (note == null || note.StudentID != user.Id)
                throw new NotFoundException("Note not found");
            return note;
        }
    }

    public class GetLessonNotesQuery : IRequest<List<LessonNoteDTO>>
    {
        public Guid CourseID { get; set; }
        public Guid LessonID { get; set; }
    }

    public class GetLessonNotesQueryHandler : IRequestHandler<GetLessonNotesQuery, List<LessonNoteDTO>>
    {
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public GetLessonNotesQueryHandler(IApplicationDBContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<List<LessonNoteDTO>> Handle(GetLessonNotesQuery request, CancellationToken ct)
        {
            var key = await NoteAccess.LessonKeyAsync(_db, _currentUser, request.CourseID, request.LessonID, ct);
            var me = _currentUser.Id!.Value;

            return await _db.LessonNotes.AsNoTracking()
                .Where(n => n.StudentID == me && n.CourseID == request.CourseID && n.LessonKey == key)
                .OrderBy(n => n.AtSecond).ThenBy(n => n.CreatedAt)
                .Select(n => new LessonNoteDTO { NoteID = n.NoteID, Body = n.Body, AtSecond = n.AtSecond, CreatedAt = n.CreatedAt, UpdatedAt = n.UpdatedAt })
                .ToListAsync(ct);
        }
    }

    public class AddLessonNoteCommand : IRequest<Guid>
    {
        public Guid CourseID { get; set; }
        public Guid LessonID { get; set; }
        public string Body { get; set; } = string.Empty;
        public int? AtSecond { get; set; }
    }

    public class AddLessonNoteCommandValidator : AbstractValidator<AddLessonNoteCommand>
    {
        public AddLessonNoteCommandValidator()
        {
            RuleFor(x => x.Body).NotEmpty().MaximumLength(LessonNote.MaxBodyLength);
            RuleFor(x => x.AtSecond).InclusiveBetween(0, 86_400);
        }
    }

    public class AddLessonNoteCommandHandler : IRequestHandler<AddLessonNoteCommand, Guid>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public AddLessonNoteCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<Guid> Handle(AddLessonNoteCommand request, CancellationToken ct)
        {
            var key = await NoteAccess.LessonKeyAsync(_db, _currentUser, request.CourseID, request.LessonID, ct);
            var note = new LessonNote(_currentUser.Id!.Value, request.CourseID, key, request.Body, request.AtSecond);
            _unitOfWork.GetRepository<ILessonNoteRepository>().Add(note);
            await _unitOfWork.CommitAsync(_currentUser.Id.Value.ToString());
            return note.NoteID;
        }
    }

    public class EditLessonNoteCommand : IRequest<Unit>
    {
        public Guid NoteID { get; set; }
        public string Body { get; set; } = string.Empty;
        public int? AtSecond { get; set; }
    }

    public class EditLessonNoteCommandValidator : AbstractValidator<EditLessonNoteCommand>
    {
        public EditLessonNoteCommandValidator()
        {
            RuleFor(x => x.Body).NotEmpty().MaximumLength(LessonNote.MaxBodyLength);
            RuleFor(x => x.AtSecond).InclusiveBetween(0, 86_400);
        }
    }

    public class EditLessonNoteCommandHandler : IRequestHandler<EditLessonNoteCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public EditLessonNoteCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<Unit> Handle(EditLessonNoteCommand request, CancellationToken ct)
        {
            var note = await NoteAccess.OwnAsync(_unitOfWork.GetRepository<ILessonNoteRepository>(), _currentUser, request.NoteID, ct);
            note.Edit(request.Body, request.AtSecond);
            await _unitOfWork.CommitAsync(_currentUser.Id!.Value.ToString());
            return Unit.Value;
        }
    }

    public class DeleteLessonNoteCommand : IRequest<Unit>
    {
        public Guid NoteID { get; set; }
    }

    public class DeleteLessonNoteCommandHandler : IRequestHandler<DeleteLessonNoteCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public DeleteLessonNoteCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<Unit> Handle(DeleteLessonNoteCommand request, CancellationToken ct)
        {
            var notes = _unitOfWork.GetRepository<ILessonNoteRepository>();
            notes.Remove(await NoteAccess.OwnAsync(notes, _currentUser, request.NoteID, ct));
            await _unitOfWork.CommitAsync(_currentUser.Id!.Value.ToString());
            return Unit.Value;
        }
    }
}
