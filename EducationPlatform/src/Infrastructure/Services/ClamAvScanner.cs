using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Application.Interface;
using Microsoft.Extensions.Configuration;

namespace Infrastructure.Services
{
    /// <summary>
    /// Sends a file to a ClamAV daemon (its INSTREAM command). Off while <c>AntiVirus:Host</c> is empty. When it is on and the
    /// daemon cannot answer, the upload fails: an unscanned file is never accepted.
    /// </summary>
    public class ClamAvScanner : IVirusScanner
    {
        private readonly string? _host;
        private readonly int _port;

        public ClamAvScanner(IConfiguration configuration)
        {
            _host = configuration["AntiVirus:Host"];
            _port = configuration.GetValue("AntiVirus:Port", 3310);
        }

        public async Task<bool> IsCleanAsync(byte[] data, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(_host))
                return true;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));

            using var client = new TcpClient();
            await client.ConnectAsync(_host, _port, timeout.Token);
            var stream = client.GetStream();

            // One chunk holding the whole file (attachments are a few MB), then an empty chunk ends the stream
            var length = new byte[4];
            await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), timeout.Token);
            BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
            await stream.WriteAsync(length, timeout.Token);
            await stream.WriteAsync(data, timeout.Token);
            await stream.WriteAsync(new byte[4], timeout.Token);

            using var reader = new StreamReader(stream, Encoding.ASCII);
            var reply = (await reader.ReadToEndAsync(timeout.Token)).TrimEnd('\0', '\n');

            if (reply.EndsWith(" OK", StringComparison.Ordinal))
                return true;
            if (reply.EndsWith(" FOUND", StringComparison.Ordinal))
                return false;
            throw new InvalidOperationException($"The virus scanner could not check the file: {reply}");
        }
    }
}
