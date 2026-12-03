using System;
using Application.Interface;
using Application.Options;
using CloudinaryDotNet;
using FluentAssertions;
using Infrastructure.Services;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace UnitTests.InfrastructureTests
{
    public class CloudinaryMediaUrlSignerTests
    {
        private const string Cloud = "democloud";
        private const string StoredUrl = "https://res.cloudinary.com/democloud/video/authenticated/v1712345678/education-platform/videos/abc123.mp4";

        private static (CloudinaryMediaUrlSigner Signer, Mock<IMediaUrlSigner> Inner) Create(string? tokenKey = null, string secret = "secret-1")
        {
            var inner = new Mock<IMediaUrlSigner>();
            inner.Setup(i => i.Protect(It.IsAny<string>())).Returns<string>(u => "inner:" + u);

            var cloudinary = new Cloudinary(new Account(Cloud, "123456", secret)) { Api = { Secure = true } };
            var signer = new CloudinaryMediaUrlSigner(
                inner.Object,
                cloudinary,
                Options.Create(new MediaOptions { CloudinaryTokenKey = tokenKey, UrlLifetimeMinutes = 30 }));

            return (signer, inner);
        }

        [Fact]
        public void AuthenticatedVideo_GetsASignedDeliveryUrl()
        {
            var (signer, inner) = Create();

            var url = signer.Protect(StoredUrl);

            url.Should().StartWith($"https://res.cloudinary.com/{Cloud}/video/authenticated/s--");
            url.Should().Contain("/v1712345678/education-platform/videos/abc123.mp4");
            inner.Verify(i => i.Protect(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void TheSignature_DependsOnTheApiSecret()
        {
            var first = Create(secret: "secret-1").Signer.Protect(StoredUrl);
            var second = Create(secret: "secret-2").Signer.Protect(StoredUrl);

            first.Should().NotBe(second);
        }

        [Fact]
        public void ASignedUrl_CanBeProtectedAgain_WithoutChangingTheVideo()
        {
            var (signer, _) = Create();

            signer.Protect(signer.Protect(StoredUrl)).Should().Be(signer.Protect(StoredUrl));
        }

        [Fact]
        public void WithATokenKey_TheLinkCarriesAnExpiringToken()
        {
            var (signer, _) = Create(tokenKey: "00112233445566778899aabbccddeeff");

            var url = signer.Protect(StoredUrl);

            url.Should().Contain("__cld_token__=");
            url.Should().Contain("exp=");
        }

        [Fact]
        public void WithoutATokenKey_NoTokenIsAdded()
        {
            Create().Signer.Protect(StoredUrl).Should().NotContain("__cld_token__");
        }

        [Theory]
        [InlineData("https://res.cloudinary.com/democloud/video/upload/v1/a.mp4")]            // public asset: not ours to sign
        [InlineData("https://res.cloudinary.com/othercloud/video/authenticated/v1/a.mp4")]    // another account
        [InlineData("https://example.com/democloud/video/authenticated/v1/a.mp4")]            // another host
        [InlineData("videos/lesson.mp4")]
        [InlineData("https://www.youtube.com/watch?v=abc")]
        [InlineData("")]
        public void OtherUrls_GoToTheInnerSigner(string url)
        {
            var (signer, inner) = Create();

            signer.Protect(url).Should().Be("inner:" + url);
            inner.Verify(i => i.Protect(url), Times.Once);
        }

        [Fact]
        public void Verification_IsLeftToTheInnerSigner()
        {
            var (signer, inner) = Create();
            inner.Setup(i => i.IsValid("videos/a.mp4", 10, "sig")).Returns(true);

            signer.IsValid("videos/a.mp4", 10, "sig").Should().BeTrue();
        }
    }

    public class CloudinaryVideoUrlTests
    {
        [Theory]
        [InlineData("https://res.cloudinary.com/c/video/authenticated/v1712345678/education-platform/videos/abc.mp4", "education-platform/videos/abc", "1712345678", "mp4")]
        [InlineData("https://res.cloudinary.com/c/video/authenticated/s--AbC_-123--/v9/folder/id.webm", "folder/id", "9", "webm")]
        [InlineData("https://res.cloudinary.com/c/video/authenticated/folder/id.mov", "folder/id", null, "mov")]
        public void StoredAndSignedUrls_AreParsed(string url, string publicId, string? version, string format)
        {
            CloudinaryVideoUrl.TryParse(url, "c", out var video).Should().BeTrue();

            video.PublicId.Should().Be(publicId);
            video.Version.Should().Be(version);
            video.Format.Should().Be(format);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("http://res.cloudinary.com/c/video/authenticated/v1/a.mp4")]                // not https
        [InlineData("https://res.cloudinary.com/c/video/authenticated/v1/a")]                   // no extension
        [InlineData("https://res.cloudinary.com/c/video/authenticated/v1/../a.mp4")]            // traversal
        [InlineData("https://res.cloudinary.com/c/image/authenticated/v1/a.png")]               // not a video
        [InlineData("https://res.cloudinary.com/c/video/upload/v1/a.mp4")]                      // public
        public void Others_AreNotAuthenticatedVideos(string? url)
        {
            CloudinaryVideoUrl.TryParse(url, "c", out _).Should().BeFalse();
        }
    }
}
