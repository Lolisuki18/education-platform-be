using Application.Interface;
using Application.Options;
using CloudinaryDotNet;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services
{
    /// <summary>
    /// Adds Cloudinary to the signing: lesson videos uploaded there are stored as <c>authenticated</c> assets, which only
    /// load through a signed link (and, with a token key, only until the link expires). Everything else goes to the inner signer.
    /// </summary>
    public class CloudinaryMediaUrlSigner : IMediaUrlSigner
    {
        private readonly IMediaUrlSigner _inner;
        private readonly Cloudinary? _cloudinary;
        private readonly string _cloudName;
        private readonly MediaOptions _media;

        public CloudinaryMediaUrlSigner(IMediaUrlSigner inner, Cloudinary? cloudinary, IOptions<MediaOptions> media)
        {
            _inner = inner;
            _cloudinary = cloudinary;
            _cloudName = cloudinary?.Api.Account.Cloud ?? string.Empty;
            _media = media.Value;
        }

        public string Protect(string url)
        {
            if (_cloudinary != null && CloudinaryVideoUrl.TryParse(url, _cloudName, out var video))
                return Sign(video);

            return _inner.Protect(url);
        }

        public bool IsValid(string relativePath, long expires, string signature) => _inner.IsValid(relativePath, expires, signature);

        private string Sign(CloudinaryVideoUrl video)
        {
            var delivery = _cloudinary!.Api.UrlVideoUp
                .Type(CloudinaryVideoUrl.DeliveryType)
                .Signed(true)
                .Format(video.Format);

            if (video.Version != null)
                delivery = delivery.Version(video.Version);

            if (!string.IsNullOrWhiteSpace(_media.CloudinaryTokenKey))
            {
                var seconds = Math.Max(1, _media.UrlLifetimeMinutes) * 60;
                delivery = delivery.AuthToken(new AuthToken(_media.CloudinaryTokenKey).Duration(seconds));
            }

            return delivery.BuildUrl(video.PublicId);
        }
    }
}
