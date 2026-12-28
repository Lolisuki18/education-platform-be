using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace IntegrationTests.Controllers
{
    /// <summary>
    /// The OpenAPI documents are the contract that generated clients (Flutter, TypeScript) are built from. They are
    /// committed under <c>Contracts/</c>; a change to the API surface fails these tests until the snapshot is updated
    /// on purpose, so a rename or a removed field is never shipped by accident.
    /// To accept an intended change: set <c>UPDATE_OPENAPI_SNAPSHOTS=1</c> and run these tests once, then review the diff.
    /// </summary>
    public class OpenApiContractTests : IntegrationTestBase
    {
        public OpenApiContractTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

        private async Task<JsonNode> GetDocumentAsync(string version)
        {
            var response = await Client.GetAsync($"/swagger/{version}/swagger.json");
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        }

        // Descriptions come from XML comments, so they carry the line endings of the checkout they were built from: CRLF on
        // Windows, LF on the CI runner. Both the file's own line endings and the escaped ones inside strings are evened out
        private static string Canonical(JsonNode node) => node.ToJsonString(Pretty).Replace("\r\n", "\n").Replace("\\r\\n", "\\n");

        private static string SnapshotDirectory()
        {
            // The source folder, not the build output, so an update lands where it can be committed
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "IntegrationTests.csproj")))
                directory = directory.Parent;

            return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("IntegrationTests.csproj not found"), "Contracts");
        }

        [Theory]
        [InlineData("v1")]
        [InlineData("v2")]
        public async Task TheOpenApiDocument_MatchesTheCommittedContract(string version)
        {
            var current = Canonical(await GetDocumentAsync(version));
            var path = Path.Combine(SnapshotDirectory(), $"openapi.{version}.json");

            if (Environment.GetEnvironmentVariable("UPDATE_OPENAPI_SNAPSHOTS") == "1" || !File.Exists(path))
            {
                Directory.CreateDirectory(SnapshotDirectory());
                File.WriteAllText(path, current + "\n");
                return;
            }

            var committed = File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd('\n');
            current.Should().Be(committed,
                $"the {version} API surface changed; if that is intended, run once with UPDATE_OPENAPI_SNAPSHOTS=1 and commit Contracts/openapi.{version}.json");
        }

        [Fact]
        public async Task V1_DeclaresOnlyV1Routes_AndV2OnlyV2Routes()
        {
            var v1 = await GetDocumentAsync("v1");
            var v2 = await GetDocumentAsync("v2");

            v1["paths"]!.AsObject().Select(p => p.Key).Should().OnlyContain(p => p.StartsWith("/api/v1/"));
            v2["paths"]!.AsObject().Select(p => p.Key).Should().OnlyContain(p => p.StartsWith("/api/v2/"));
            v2["paths"]!.AsObject().Count.Should().Be(v1["paths"]!.AsObject().Count, "v2 offers every endpoint v1 does");
        }

        [Fact]
        public async Task TheOrderStatus_IsDescribedWithTheNamesTheVersionActuallyWrites()
        {
            var v1 = (await GetDocumentAsync("v1"))["components"]!["schemas"]!;
            var v2 = (await GetDocumentAsync("v2"))["components"]!["schemas"]!;

            string[] Values(JsonNode schemas, string name) =>
                schemas[name]!["enum"]!.AsArray().Select(v => v!.GetValue<string>()).ToArray();

            // A client generated from the document must be able to read what the server sends
            Values(v1, "OrderStatus").Should().BeEquivalentTo("Created", "Pending", "Cancelled", "Refunded");
            Values(v2, "OrderStatusV2").Should().BeEquivalentTo("Created", "Paid", "Cancelled", "Refunded");
        }

        [Fact]
        public async Task TheBearerSecuritySchemeIsDeclared()
        {
            var v2 = await GetDocumentAsync("v2");

            v2["components"]!["securitySchemes"]!["Bearer"].Should().NotBeNull();
            v2["paths"]!.AsObject().Count.Should().BeGreaterThan(0);
        }
    }
}
