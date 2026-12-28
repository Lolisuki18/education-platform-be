using FluentValidation;

namespace Application.Features.Enrollments.Commands
{
    public class UpdateLessonProgressCommandValidator : AbstractValidator<UpdateLessonProgressCommand>
    {
        public UpdateLessonProgressCommandValidator()
        {
            RuleFor(x => x.EnrollmentID)
                .NotEmpty().WithMessage("EnrollmentID is required.");

            RuleFor(x => x.ChapterID)
                .NotEmpty().WithMessage("ChapterID is required.");

            RuleFor(x => x.LessonID)
                .NotEmpty().WithMessage("LessonID is required.");

            RuleFor(x => x.PositionSeconds)
                .InclusiveBetween(0, 86_400).WithMessage("PositionSeconds must be between 0 and 86400.");
        }
    }
}
