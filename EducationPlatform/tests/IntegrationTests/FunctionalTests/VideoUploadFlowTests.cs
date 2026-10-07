using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using API.Models.Common;
using FluentAssertions;
using Xunit;

namespace IntegrationTests.FunctionalTests
{
    /// <summary>A lesson video is uploaded in chunks by a teacher, then assembled.</summary>
    public class VideoUploadFlowTests : IntegrationTestBase
    {
        public VideoUploadFlowTests(CustomWebApplicationFactory factory) : base(factory)
        {
        }

        // The first bytes of an MP4 file: box size, then "ftyp"
        private static byte[] FirstChunk() => new byte[] { 0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x70, 0x34, 0x32, 1, 2, 3, 4 };

        // Everything after the first chunk is plain video data: it does not look like any file header
        private static byte[] LaterChunk(byte seed) => Enumerable.Range(0, 64).Select(i => (byte)(seed + i)).ToArray();

        private Task<System.Net.Http.HttpResponseMessage> SendChunk(string uploadId, int index, byte[] bytes, string fileName = "lesson.mp4")
        {
            var content = CreateMultipartFormContent(
                new Dictionary<string, string> { { "UploadId", uploadId }, { "Index", index.ToString() } },
                bytes, "Chunk", fileName, "application/octet-stream");
            return Client.PostAsync("/api/courses/upload-chunk", content);
        }

        [Fact]
        public async Task AVideoUploadedInSeveralChunks_IsAcceptedChunkByChunk_AndCanBeCompleted()
        {
            await LoginExistingUserAsync("teacher@example.com", "Password123!");
            var uploadId = Guid.NewGuid().ToString();

            (await SendChunk(uploadId, 0, FirstChunk())).StatusCode.Should().Be(HttpStatusCode.OK);
            (await SendChunk(uploadId, 1, LaterChunk(10))).StatusCode.Should().Be(HttpStatusCode.OK);
            (await SendChunk(uploadId, 2, LaterChunk(100))).StatusCode.Should().Be(HttpStatusCode.OK);

            var complete = await Client.PostAsync("/api/courses/complete-upload", CreateMultipartFormContent(
                new Dictionary<string, string> { { "UploadId", uploadId }, { "Extension", "mp4" } }));

            complete.StatusCode.Should().Be(HttpStatusCode.OK, await complete.Content.ReadAsStringAsync());
            var body = await complete.Content.ReadAsStringAsync();
            body.Should().Contain($"videos/{uploadId}.mp4");
        }

        [Fact]
        public async Task TheFirstChunk_MustBeAVideo_ButLaterChunksNeedNotLookLikeOne()
        {
            await LoginExistingUserAsync("teacher@example.com", "Password123!");
            var uploadId = Guid.NewGuid().ToString();

            (await SendChunk(uploadId, 0, LaterChunk(10))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await SendChunk(uploadId, 0, new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34 }, "lesson.mp4")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await SendChunk(uploadId, 0, FirstChunk())).StatusCode.Should().Be(HttpStatusCode.OK);
            (await SendChunk(uploadId, 1, LaterChunk(10), "blob")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Fact]
        public async Task StudentsCannotUpload()
        {
            await LoginExistingUserAsync("student@example.com", "Password123!");

            (await SendChunk(Guid.NewGuid().ToString(), 0, FirstChunk())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }
}
