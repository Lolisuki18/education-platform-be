using Application.Exceptions;
using Application.Helpers;
using Application.Options;
using FluentAssertions;
using Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace UnitTests.InfrastructureTests
{
    public class VideoChunkValidationTests
    {
        private static readonly byte[] Mp4Start = { 0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x70, 0x34, 0x32 };
        private static readonly byte[] WebmStart = { 0x1A, 0x45, 0xDF, 0xA3, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x1F };
        private static readonly byte[] PlainData = Enumerable.Range(10, 64).Select(i => (byte)i).ToArray();

        private static void Validate(byte[] bytes, int index) =>
            FileValidator.ValidateVideoChunk(new MemoryStream(bytes), bytes.Length, index);

        [Fact]
        public void TheFirstChunk_MustStartLikeAVideoFile()
        {
            ((Action)(() => Validate(Mp4Start, 0))).Should().NotThrow();
            ((Action)(() => Validate(WebmStart, 0))).Should().NotThrow();
        }

        [Fact]
        public void TheFirstChunk_OfSomethingElse_IsRefused()
        {
            // A PDF, a script and plain bytes are not videos
            ((Action)(() => Validate(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34 }, 0))).Should().Throw<BadRequestException>();
            ((Action)(() => Validate("<script>alert(1)</script>"u8.ToArray(), 0))).Should().Throw<BadRequestException>();
            ((Action)(() => Validate(PlainData, 0))).Should().Throw<BadRequestException>();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(500)]
        public void LaterChunks_AreRawVideoData_AndMustNotBeJudgedByTheirBytes(int index)
        {
            ((Action)(() => Validate(PlainData, index))).Should().NotThrow();
        }

        [Fact]
        public void ATooShortFirstChunk_IsRefused()
        {
            ((Action)(() => Validate(new byte[] { 0, 0, 0 }, 0))).Should().Throw<BadRequestException>();
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        public void AnEmptyChunk_IsRefused(int index)
        {
            var act = () => FileValidator.ValidateVideoChunk(new MemoryStream(), 0, index);

            act.Should().Throw<BadRequestException>().WithMessage("Empty chunk");
        }

        [Fact]
        public void TheStreamPosition_IsLeftWhereItWas()
        {
            var stream = new MemoryStream(Mp4Start);

            FileValidator.ValidateVideoChunk(stream, Mp4Start.Length, 0);

            stream.Position.Should().Be(0);
        }
    }

    public class VideoAssemblyTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "ep-assembly-tests-" + Guid.NewGuid());
        private readonly Guid _teacher = Guid.NewGuid();

        public VideoAssemblyTests() => Directory.CreateDirectory(_root);

        public void Dispose()
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        private StorageService CreateService()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new[] { new KeyValuePair<string, string?>("Storage:RootPath", _root) })
                .Build();

            return new StorageService(configuration, NullLogger<StorageService>.Instance, Options.Create(new UploadOptions()));
        }

        private static MemoryStream Chunk(params byte[] bytes) => new(bytes);

        [Fact]
        public async Task Chunks_AreJoinedInIndexOrder_EvenWhenSentOutOfOrder_AndTenIsAfterNine()
        {
            var service = CreateService();
            var uploadId = Guid.NewGuid().ToString();

            // Sent in a scrambled order; 10 must come after 9 (numeric order, not alphabetical)
            foreach (var index in new[] { 10, 2, 0, 1, 3, 4, 5, 6, 7, 8, 9 })
                await service.SaveChunkAsync(Chunk((byte)index), uploadId, index, _teacher, CancellationToken.None);

            var path = await service.CompleteUploadAsync(uploadId, "mp4", _teacher, CancellationToken.None);

            File.ReadAllBytes(Path.Combine(_root, path)).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10);
        }

        [Fact]
        public async Task AMissingChunk_StopsTheUpload_InsteadOfProducingACorruptVideo()
        {
            var service = CreateService();
            var uploadId = Guid.NewGuid().ToString();
            await service.SaveChunkAsync(Chunk(1), uploadId, 0, _teacher, CancellationToken.None);
            await service.SaveChunkAsync(Chunk(3), uploadId, 2, _teacher, CancellationToken.None);

            var act = () => service.CompleteUploadAsync(uploadId, "mp4", _teacher, CancellationToken.None);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Contain("Chunk 1 is missing");
            File.Exists(Path.Combine(_root, "videos", $"{uploadId}.mp4")).Should().BeFalse();
        }

        [Fact]
        public async Task ATheUploadMustStartAtChunkZero()
        {
            var service = CreateService();
            var uploadId = Guid.NewGuid().ToString();
            await service.SaveChunkAsync(Chunk(2), uploadId, 1, _teacher, CancellationToken.None);

            var act = () => service.CompleteUploadAsync(uploadId, "mp4", _teacher, CancellationToken.None);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Contain("Chunk 0 is missing");
        }

        [Fact]
        public async Task AnUploadWithoutAnyChunk_CannotBeCompleted()
        {
            var service = CreateService();
            var uploadId = Guid.NewGuid().ToString();
            Directory.CreateDirectory(Path.Combine(_root, "temp", uploadId));

            var act = () => service.CompleteUploadAsync(uploadId, "mp4", _teacher, CancellationToken.None);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage("No chunks were uploaded.");
        }
    }
}
