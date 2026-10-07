using Application.Exceptions;
using Application.Helpers;
using FluentAssertions;
using Xunit;

namespace UnitTests.Application
{
    public class ImageValidationTests
    {
        private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0 };
        private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A };
        private static readonly byte[] Pdf = { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 };

        private static void Validate(byte[] bytes, string extension) =>
            FileValidator.ValidateImage(new MemoryStream(bytes), bytes.Length, extension);

        [Theory]
        [InlineData(".jpg")]
        [InlineData(".JPEG")]
        [InlineData("jpg")]
        public void AJpeg_IsAccepted(string extension)
        {
            ((Action)(() => Validate(Jpeg, extension))).Should().NotThrow();
        }

        [Theory]
        [InlineData(".png")]
        [InlineData("PNG")]
        public void APng_IsAccepted(string extension)
        {
            ((Action)(() => Validate(Png, extension))).Should().NotThrow();
        }

        [Theory]
        [InlineData(".pdf")]
        [InlineData(".zip")]
        [InlineData(".mp4")]
        [InlineData(".svg")]
        [InlineData(".html")]
        [InlineData("")]
        public void OtherFileTypes_AreNotImages(string extension)
        {
            ((Action)(() => Validate(Jpeg, extension))).Should().Throw<BadRequestException>();
        }

        [Fact]
        public void APdfRenamedToJpg_IsRefused()
        {
            ((Action)(() => Validate(Pdf, ".jpg"))).Should().Throw<BadRequestException>().WithMessage("*does not match*");
        }

        [Fact]
        public void APngNamedAsJpg_IsRefused_BecauseTheTypeMustMatchTheName()
        {
            ((Action)(() => Validate(Png, ".jpg"))).Should().Throw<BadRequestException>();
            ((Action)(() => Validate(Jpeg, ".png"))).Should().Throw<BadRequestException>();
        }

        [Fact]
        public void AnImageOverTenMegabytes_IsRefused()
        {
            var act = () => FileValidator.ValidateImage(new MemoryStream(Jpeg), 11L * 1024 * 1024, ".jpg");

            act.Should().Throw<BadRequestException>().WithMessage("*larger than 10MB*");
        }

        [Fact]
        public void NoFile_IsNotAnError_BecauseTheImageIsOptional()
        {
            ((Action)(() => FileValidator.ValidateImage(null, 0, ".jpg"))).Should().NotThrow();
            ((Action)(() => FileValidator.ValidateImage(new MemoryStream(), 0, ".jpg"))).Should().NotThrow();
        }

        [Fact]
        public void TheStreamPosition_IsLeftWhereItWas()
        {
            var stream = new MemoryStream(Jpeg);

            FileValidator.ValidateImage(stream, Jpeg.Length, ".jpg");

            stream.Position.Should().Be(0);
        }
    }
}
