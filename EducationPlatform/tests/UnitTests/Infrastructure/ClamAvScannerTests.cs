using System.Net;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace UnitTests.InfrastructureTests
{
    public class ClamAvScannerTests
    {
        private static ClamAvScanner Scanner(string? host, int port) => new(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AntiVirus:Host"] = host, ["AntiVirus:Port"] = port.ToString() })
            .Build());

        /// <summary>Plays clamd: reads the INSTREAM request up to its empty last chunk and answers.</summary>
        private static async Task<(bool Clean, byte[] Received)> ScanAsync(string reply, byte[] file)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var server = Task.Run(async () =>
                {
                    using var client = await listener.AcceptTcpClientAsync();
                    var stream = client.GetStream();
                    var received = new byte["zINSTREAM\0".Length + 4 + file.Length + 4];
                    await stream.ReadExactlyAsync(received);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(reply + "\0"));
                    return received;
                });
                var clean = await Scanner("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port).IsCleanAsync(file, CancellationToken.None);
                return (clean, await server);
            }
            finally
            {
                listener.Stop();
            }
        }

        [Fact]
        public async Task SendsTheFile_AndReadsTheVerdict()
        {
            var (clean, received) = await ScanAsync("stream: OK", new byte[] { 1, 2, 3 });
            clean.Should().BeTrue();
            received.Skip(10).Should().Equal(0, 0, 0, 3, 1, 2, 3, 0, 0, 0, 0);

            (await ScanAsync("stream: Eicar-Test-Signature FOUND", new byte[] { 1 })).Clean.Should().BeFalse();
        }

        [Fact]
        public async Task AnErrorIsNotClean_AndNoHostMeansNoScan()
        {
            var act = () => ScanAsync("INSTREAM size limit exceeded. ERROR", new byte[] { 1 });
            await act.Should().ThrowAsync<InvalidOperationException>();

            (await Scanner("", 1).IsCleanAsync(new byte[] { 1 }, CancellationToken.None)).Should().BeTrue();
        }
    }
}
