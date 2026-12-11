using Application.Exceptions;
using Application.Interface;
using Domain.Common.Interfaces;
using Domain.CourseManagement.Aggregate;
using Domain.Exceptions;
using FluentValidation;
using Mediation;
using Microsoft.EntityFrameworkCore;

namespace Application.Features.StudentReview.Command
{
    /// <summary>The teacher of the course answers a review in public; an empty <see cref="Reply"/> is not allowed (use the delete endpoint to remove it).</summary>
    public class ReplyToReviewCommand : IRequest<Unit>
    {
        public Guid CourseId { get; set; }
        public Guid ReviewId { get; set; }
        public string Reply { get; set; } = string.Empty;
    }

    public class ReplyToReviewCommandValidator : AbstractValidator<ReplyToReviewCommand>
    {
        public ReplyToReviewCommandValidator()
        {
            RuleFor(x => x.Reply).NotEmpty().MaximumLength(Domain.CourseManagement.Entity.CourseReview.MaxReplyLength);
        }
    }

    public class ReplyToReviewCommandHandler : IRequestHandler<ReplyToReviewCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;
        private readonly INotificationService _notificationService;
        private readonly TimeProvider _time;

        public ReplyToReviewCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser,
            INotificationService notificationService, TimeProvider time)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
            _notificationService = notificationService;
            _time = time;
        }

        public async Task<Unit> Handle(ReplyToReviewCommand request, CancellationToken ct)
        {
            var review = await ReviewOfMyCourseAsync.LoadAsync(_unitOfWork, _db, _currentUser, request.CourseId, request.ReviewId, ct);

            try
            {
                review.ReplyAsTeacher(request.Reply, _time.GetUtcNow().UtcDateTime);
            }
            catch (DomainException ex)
            {
                throw new BadRequestException(ex.Message);
            }

            await _notificationService.SendAsync(review.StudentID.ToString(), "The teacher answered your review",
                request.Reply.Length <= 120 ? request.Reply : request.Reply[..117] + "...", ct);
            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(_currentUser.Id!.Value.ToString());
            return Unit.Value;
        }
    }

    public class RemoveReviewReplyCommand : IRequest<Unit>
    {
        public Guid CourseId { get; set; }
        public Guid ReviewId { get; set; }
    }

    public class RemoveReviewReplyCommandHandler : IRequestHandler<RemoveReviewReplyCommand, Unit>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IApplicationDBContext _db;
        private readonly ICurrentUser _currentUser;

        public RemoveReviewReplyCommandHandler(IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser)
        {
            _unitOfWork = unitOfWork;
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<Unit> Handle(RemoveReviewReplyCommand request, CancellationToken ct)
        {
            var review = await ReviewOfMyCourseAsync.LoadAsync(_unitOfWork, _db, _currentUser, request.CourseId, request.ReviewId, ct);
            review.RemoveTeacherReply();
            await _unitOfWork.BeginTransactionAsync();
            await _unitOfWork.CommitAsync(_currentUser.Id!.Value.ToString());
            return Unit.Value;
        }
    }

    internal static class ReviewOfMyCourseAsync
    {
        /// <summary>The review, if it belongs to the given course and the signed-in user teaches that course.</summary>
        public static async Task<Domain.CourseManagement.Entity.CourseReview> LoadAsync(
            IUnitOfWork unitOfWork, IApplicationDBContext db, ICurrentUser currentUser, Guid courseId, Guid reviewId, CancellationToken ct)
        {
            if (!currentUser.Id.HasValue)
                throw new AuthenticateException("User must be authenticated.");

            var teacherId = await db.Courses.AsNoTracking().Where(c => c.CourseID == courseId).Select(c => (Guid?)c.TeacherID).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException($"Course with ID: {courseId} is not found");
            if (teacherId != currentUser.Id.Value)
                throw new ForbiddenException("Only the teacher of the course can answer its reviews");

            var review = await unitOfWork.GetRepository<ICourseReviewRepository>().GetByIdAsync(reviewId, ct);
            if (review == null || review.CourseID != courseId || review.DeleteAt != null)
                throw new NotFoundException("Review not found");
            return review;
        }
    }
}
