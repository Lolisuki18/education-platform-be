using System;
using Domain.EnrollmentManagement.Aggregate;
using Domain.Exceptions;
using Domain.OrderManagement.Aggregate;
using Domain.OrderManagement.Enum;
using Domain.OrderManagement.ValueObject;
using FluentAssertions;
using Xunit;

namespace UnitTests.DomainTests.LearningRecords
{
    public class AssignmentSubmissionTests
    {
        private static AssignmentSubmission NewSubmission(string content = "my answer") =>
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), content);

        [Fact]
        public void AnAnswer_CannotBeEmpty_OrTooLong()
        {
            var empty = () => NewSubmission("   ");
            empty.Should().Throw<DomainException>();

            var tooLong = () => NewSubmission(new string('x', AssignmentSubmission.MaxContentLength + 1));
            tooLong.Should().Throw<DomainException>();
        }

        [Fact]
        public void TheStudent_CanSendAgain_UntilItIsGraded()
        {
            var submission = NewSubmission();
            submission.Resubmit("better answer");
            submission.Content.Should().Be("better answer");

            submission.Grade(8, 10, "Good", Guid.NewGuid());

            submission.IsGraded.Should().BeTrue();
            var again = () => submission.Resubmit("too late");
            again.Should().Throw<DomainException>();
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(11)]
        public void AMark_MustBeBetweenZeroAndTheMaximum(int score)
        {
            var grade = () => NewSubmission().Grade(score, 10, null, Guid.NewGuid());
            grade.Should().Throw<DomainException>();
        }

        [Fact]
        public void TheTeacher_CanCorrectAMark()
        {
            var submission = NewSubmission();
            var teacher = Guid.NewGuid();
            submission.Grade(3, 10, "weak", teacher);
            submission.Grade(9, 10, "  ", teacher);

            submission.Score.Should().Be(9);
            submission.Feedback.Should().BeNull();
            submission.GradedBy.Should().Be(teacher);
        }
    }

    public class CertificateTests
    {
        [Fact]
        public void TheCode_LooksLikeACode_AndDiffersEachTime()
        {
            var codes = new System.Collections.Generic.HashSet<string>();
            for (var i = 0; i < 200; i++)
            {
                var code = Certificate.NewCode();
                code.Should().MatchRegex("^EP-[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$");
                codes.Add(code);
            }
            codes.Should().HaveCount(200);
        }

        [Fact]
        public void ACertificate_NeedsItsEnrollmentStudentAndCourse()
        {
            var make = () => new Certificate(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), Guid.NewGuid());
            make.Should().Throw<DomainException>();
        }
    }

    public class RefundRequestTests
    {
        private static RefundRequest NewRequest(decimal amount = 100m, string reason = "not for me") =>
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), amount, reason, DateTime.UtcNow);

        [Fact]
        public void ARequest_NeedsAReason_AndSomethingToRefund()
        {
            var noReason = () => NewRequest(reason: " ");
            noReason.Should().Throw<DomainException>();

            var free = () => NewRequest(amount: 0m);
            free.Should().Throw<DomainException>();
        }

        [Fact]
        public void ADecision_NeedsANote_AndCanBeMadeOnce()
        {
            var request = NewRequest();
            var admin = Guid.NewGuid();

            var noNote = () => request.Approve(admin, " ", DateTime.UtcNow);
            noNote.Should().Throw<DomainException>();

            request.Approve(admin, "TRANSFER-1", DateTime.UtcNow);
            request.Status.Should().Be(RefundStatus.Approved);
            request.ResolutionNote.Should().Be("TRANSFER-1");

            var twice = () => request.Reject(admin, "changed my mind", DateTime.UtcNow);
            twice.Should().Throw<DomainException>();
        }

        [Fact]
        public void OnlyAPaidOrder_CanBeRefunded()
        {
            var order = new Order(Guid.NewGuid(), Commission.Create(Order.PLATFORM_COMMISSION_RATE, 1000m), Guid.NewGuid(), Guid.NewGuid(), null);

            var unpaid = () => order.Refund();
            unpaid.Should().Throw<DomainException>();

            order.StudentPaid(DateTime.UtcNow);
            order.Refund();
            order.Status.Should().Be(OrderStatus.Refunded);
            order.IsPaid.Should().BeFalse();
        }
    }
}
