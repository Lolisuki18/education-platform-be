using System.Security.Cryptography;
using System.Text;
using Application.Interface;

namespace Infrastructure.Services
{
    public class PayOSSignatureVerifier : IPayOSSignatureVerifier
    {
        public bool VerifyWebhookSignature(IDictionary<string, string?> data, string signature, string checksumKey)
        {
            if (string.IsNullOrEmpty(signature))
                return false;

            var queryString = string.Join("&", data
                .Where(p => p.Key != "signature")
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => $"{p.Key}={p.Value ?? string.Empty}"));

            return SignatureMatches(Sign(queryString, checksumKey), signature);
        }

        public bool VerifyRedirectSignature(
            string amount,
            string cancel,
            string code,
            string id,
            string orderCode,
            string status,
            string signature,
            string checksumKey)
        {
            if (string.IsNullOrEmpty(signature))
                return false;

            // amount is not returned in PayOS redirect callbacks.
            string raw = $"cancel={cancel.ToLowerInvariant()}&code={code}&id={id}&orderCode={orderCode}&status={status}";

            return SignatureMatches(Sign(raw, checksumKey), signature);
        }

        /// <summary>Compares in constant time, so the response time says nothing about how much of a forged signature was right.</summary>
        private static bool SignatureMatches(string expected, string actual)
        {
            return CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(expected),
                Encoding.ASCII.GetBytes(actual.ToLowerInvariant()));
        }

        private static string Sign(string raw, string checksumKey)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(checksumKey));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(raw));
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }
    }
}
