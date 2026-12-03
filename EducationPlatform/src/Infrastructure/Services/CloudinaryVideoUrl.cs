using System.Text.RegularExpressions;

namespace Infrastructure.Services
{
    /// <summary>A Cloudinary video stored with delivery type <c>authenticated</c>: it has no usable public URL.</summary>
    public sealed record CloudinaryVideoUrl(string PublicId, string? Version, string Format)
    {
        public const string DeliveryType = "authenticated";

        private static readonly Regex SignatureSegment = new(@"^s--[A-Za-z0-9_-]+--$", RegexOptions.Compiled);
        private static readonly Regex VersionSegment = new(@"^v\d+$", RegexOptions.Compiled);

        /// <summary>Reads <c>https://res.cloudinary.com/{cloud}/video/authenticated/[s--sig--/][v123/]folder/id.mp4</c>.</summary>
        public static bool TryParse(string? url, string cloudName, out CloudinaryVideoUrl video)
        {
            video = null!;

            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                return false;

            if (!uri.Host.Equals("res.cloudinary.com", StringComparison.OrdinalIgnoreCase))
                return false;

            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 5
                || !segments[0].Equals(cloudName, StringComparison.Ordinal)
                || !segments[1].Equals("video", StringComparison.Ordinal)
                || !segments[2].Equals(DeliveryType, StringComparison.Ordinal))
            {
                return false;
            }

            var rest = segments.Skip(3).ToList();
            if (SignatureSegment.IsMatch(rest[0]))
                rest.RemoveAt(0);

            string? version = null;
            if (rest.Count > 0 && VersionSegment.IsMatch(rest[0]))
            {
                version = rest[0][1..];
                rest.RemoveAt(0);
            }

            if (rest.Count == 0)
                return false;

            var path = Uri.UnescapeDataString(string.Join('/', rest));
            var dot = path.LastIndexOf('.');
            if (dot <= 0 || dot == path.Length - 1 || path.Contains(".."))
                return false;

            video = new CloudinaryVideoUrl(path[..dot], version, path[(dot + 1)..]);
            return true;
        }
    }
}
