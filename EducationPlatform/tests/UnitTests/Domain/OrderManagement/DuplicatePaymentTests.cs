using Domain.Exceptions;
using Domain.OrderManagement.Aggregate;
using Domain.OrderManagement.Enum;
using FluentAssertions;
using Xunit;

namespace UnitTests.DomainTests.OrderManagement
{
    public class DuplicatePaymentTests
    {
        private static DuplicatePayment NewDuplicate() =>
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 250_000m, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        [Fact]
        public void ANewDuplicate_IsOpen()
        {
            var duplicate = NewDuplicate();

            duplicate.Status.Should().Be(DuplicatePaymentStatus.Open);
            duplicate.ResolvedAt.Should().BeNull();
            duplicate.Amount.Should().Be(250_000m);
        }

        [Theory]
        [InlineData("00000000-0000-0000-0000-000000000000", false, false)]
        [InlineData("11111111-1111-1111-1111-111111111111", true, false)]
        public void ItNeedsItsOrderStudentAndCourse(string id, bool emptyStudent, bool emptyCourse)
        {
            var guid = Guid.Parse(id);
            var act = () => new DuplicatePayment(guid, emptyStudent ? Guid.Empty : Guid.NewGuid(), emptyCourse ? Guid.Empty : Guid.NewGuid(), 1m, DateTime.UtcNow);

            act.Should().Throw<DomainException>();
        }

        [Fact]
        public void ARefund_RecordsWhoWhenAndTheReference()
        {
            var duplicate = NewDuplicate();
            var admin = Guid.NewGuid();
            var now = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

            duplicate.MarkRefunded(admin, "  FT26123456789  ", now);

            duplicate.Status.Should().Be(DuplicatePaymentStatus.Refunded);
            duplicate.ResolvedAt.Should().Be(now);
            duplicate.ResolvedByUserID.Should().Be(admin);
            duplicate.ResolutionNote.Should().Be("FT26123456789");
        }

        [Fact]
        public void Dismissing_NeedsAReason_AndRefundingNeedsAReference()
        {
            var duplicate = NewDuplicate();

            var dismiss = () => duplicate.Dismiss(Guid.NewGuid(), " ", DateTime.UtcNow);
            var refund = () => duplicate.MarkRefunded(Guid.NewGuid(), "", DateTime.UtcNow);

            dismiss.Should().Throw<DomainException>();
            refund.Should().Throw<DomainException>();
            duplicate.Status.Should().Be(DuplicatePaymentStatus.Open);
        }

        [Fact]
        public void AResolvedDuplicate_CannotBeResolvedAgain()
        {
            var duplicate = NewDuplicate();
            duplicate.MarkRefunded(Guid.NewGuid(), "ref-1", DateTime.UtcNow);

            var again = () => duplicate.MarkRefunded(Guid.NewGuid(), "ref-2", DateTime.UtcNow);
            var dismissAfter = () => duplicate.Dismiss(Guid.NewGuid(), "changed my mind", DateTime.UtcNow);

            again.Should().Throw<DomainException>().WithMessage("*already refunded*");
            dismissAfter.Should().Throw<DomainException>();
            duplicate.ResolutionNote.Should().Be("ref-1");
        }

        [Fact]
        public void ANoteIsLimitedInLength()
        {
            var duplicate = NewDuplicate();

            var act = () => duplicate.Dismiss(Guid.NewGuid(), new string('x', DuplicatePayment.MaxNoteLength + 1), DateTime.UtcNow);

            act.Should().Throw<DomainException>();
        }
    }
}
