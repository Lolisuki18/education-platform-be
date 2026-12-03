using System.Reflection;
using System.Text.Json;
using Domain.OrderManagement.Enum;
using FluentAssertions;
using Xunit;

namespace UnitTests.Api
{
    /// <summary>The API describes statuses and types by name, so the frontend does not need a table of numbers.</summary>
    public class EnumSerializationTests
    {
        // Enums that never leave the server
        private static readonly string[] Internal = { "RefreshResult", "PayOSWebhookResult" };

        [Fact]
        public void EveryPublicEnumOfTheDomainAndApplication_IsWrittenAsItsName()
        {
            var enums = new[] { typeof(Domain.Common.SafeUrl).Assembly, typeof(global::Application.ApplicationDI).Assembly }
                .SelectMany(a => a.GetTypes())
                .Where(t => t.IsEnum && (t.IsPublic || t.IsNestedPublic) && !Internal.Contains(t.Name))
                .ToList();

            enums.Should().NotBeEmpty();

            var plain = enums
                .Where(t => !t.GetCustomAttributes<System.Text.Json.Serialization.JsonConverterAttribute>().Any())
                .Select(t => t.FullName)
                .ToList();

            plain.Should().BeEmpty("a status written as a number cannot be understood without the source code");
        }

        [Fact]
        public void AStatus_IsWrittenAsText_AndReadFromTextOrANumber()
        {
            JsonSerializer.Serialize(OrderStatus.Paid).Should().Be("\"Pending\"", "API v1 clients know the paid state by its historical name");
            JsonSerializer.Deserialize<OrderStatus>("\"Cancelled\"").Should().Be(OrderStatus.Cancelled);
            JsonSerializer.Deserialize<OrderStatus>("3").Should().Be(OrderStatus.Cancelled);
        }
    }
}
