using Application.Common;
using FluentAssertions;
using Xunit;

namespace UnitTests.Application.Common
{
    public class CursorTests
    {
        [Fact]
        public void ACursor_SurvivesTheRoundTrip_ExactlyToTheTick()
        {
            var original = new Cursor(new DateTime(2026, 12, 3, 8, 15, 30, DateTimeKind.Utc).AddTicks(1234567), Guid.NewGuid());

            Cursor.TryDecode(original.Encode(), out var decoded).Should().BeTrue();

            decoded.At.Ticks.Should().Be(original.At.Ticks);
            decoded.Id.Should().Be(original.Id);
        }

        [Fact]
        public void TheEncodedCursor_IsSafeInAUrl()
        {
            var text = new Cursor(DateTime.UtcNow, Guid.NewGuid()).Encode();

            text.Should().MatchRegex("^[A-Za-z0-9_-]+$");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("not a cursor")]
        [InlineData("////")]
        [InlineData("YWJj")]                       // "abc": valid base64url, wrong content
        [InlineData("MTIzLm5vdC1hLWd1aWQ")]        // "123.not-a-guid"
        public void ABrokenOrMissingCursor_IsRejected_NotThrown(string? value)
        {
            Cursor.TryDecode(value, out _).Should().BeFalse();
        }

        [Fact]
        public void ATickCountBeyondTheCalendar_IsRejected()
        {
            var tooBig = System.Text.Encoding.UTF8.GetBytes($"{long.MaxValue}.{Guid.NewGuid():N}");

            Cursor.TryDecode(System.Buffers.Text.Base64Url.EncodeToString(tooBig), out _).Should().BeFalse();
        }
    }
}
