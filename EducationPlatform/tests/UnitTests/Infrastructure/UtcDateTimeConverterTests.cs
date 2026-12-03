using System;
using FluentAssertions;
using Infrastructure.Persistence;
using Xunit;

namespace UnitTests.InfrastructureTests
{
    public class UtcDateTimeConverterTests
    {
        private static readonly UtcDateTimeConverter Converter = new();
        private static readonly NullableUtcDateTimeConverter NullableConverter = new();

        [Fact]
        public void LocalValueRead_BecomesTheSameMomentInUtc()
        {
            var local = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Local);

            var read = (DateTime)Converter.ConvertFromProvider(local)!;

            read.Kind.Should().Be(DateTimeKind.Utc);
            read.Should().Be(local.ToUniversalTime());
        }

        [Fact]
        public void UnspecifiedValue_IsTakenAsUtc()
        {
            var unspecified = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Unspecified);

            var written = (DateTime)Converter.ConvertToProvider(unspecified)!;

            written.Kind.Should().Be(DateTimeKind.Utc);
            written.Hour.Should().Be(12);
        }

        [Fact]
        public void UtcValue_IsLeftAlone()
        {
            var utc = DateTime.UtcNow;

            Converter.ConvertToProvider(utc).Should().Be(utc);
        }

        [Fact]
        public void NullStaysNull_AndValuesAreNormalised()
        {
            NullableConverter.ConvertToProvider(null).Should().BeNull();

            var local = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Local);
            ((DateTime?)NullableConverter.ConvertFromProvider(local))!.Value.Kind.Should().Be(DateTimeKind.Utc);
        }
    }
}
