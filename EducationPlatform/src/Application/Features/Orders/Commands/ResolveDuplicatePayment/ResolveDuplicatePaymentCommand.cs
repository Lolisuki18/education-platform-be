using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.Exceptions;
using Domain.OrderManagement.Aggregate;
using FluentValidation;
using Mediation;

namespace Application.Features.Orders.Commands.ResolveDuplicatePayment
{
    public class ResolveDuplicatePaymentCommand : IRequest<Unit>
    {
        public Guid DuplicatePaymentID { get; set; }

        /// <summary>true: the money was returned (<see cref="Note"/> is the refund reference); false: no refund is due (<see cref="Note"/> is the reason).</summary>
        public bool Refunded { get; set; }

        public string Note { get; set; } = string.Empty;
    }

    public class ResolveDuplicatePaymentCommandValidator : AbstractValidator<ResolveDuplicatePaymentCommand>
    {
        public ResolveDuplicatePaymentCommandValidator()
        {
            RuleFor(c => c.DuplicatePaymentID).NotEmpty();
            RuleFor(c => c.Note)
                .NotEmpty().WithMessage("A note is required: the refund reference, or the reason for not refunding.")
                .MaximumLength(DuplicatePayment.MaxNoteLength);
        }
    }

    public class ResolveDuplicatePaymentCommandHandler : IRequestHandler<ResolveDuplicatePaymentCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;
        private readonly TimeProvider _time;

        public ResolveDuplicatePaymentCommandHandler(IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider time)
        {
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
            _time = time;
        }

        public async Task<Unit> Handle(ResolveDuplicatePaymentCommand request, CancellationToken cancellationToken)
        {
            if (!_currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var repository = _unitOfWork.GetRepository<IDuplicatePaymentRepository>();
            var duplicate = await repository.GetByIdAsync(request.DuplicatePaymentID, cancellationToken)
                ?? throw new NotFoundException("Duplicate payment not found.");

            try
            {
                var now = _time.GetUtcNow().UtcDateTime;
                if (request.Refunded)
                    duplicate.MarkRefunded(_currentUser.Id.Value, request.Note, now);
                else
                    duplicate.Dismiss(_currentUser.Id.Value, request.Note, now);
            }
            catch (DomainException ex)
            {
                // Resolving twice is a conflict with the current state, not a server fault
                throw new ConflictException(ex.Message);
            }

            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(_currentUser.Id.Value.ToString());

            return Unit.Value;
        }
    }
}
