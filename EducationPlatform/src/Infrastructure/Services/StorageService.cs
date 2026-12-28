using Application.Interface;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Application.Exceptions;
using Application.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services
{
    public class StorageService : IStorageService
    {
        #region Attributes
        private readonly string root;
        private readonly Cloudinary? _cloudinary;
        private readonly ILogger<StorageService> _logger;
        private readonly UploadOptions _uploadOptions;

        private const string OwnerMarkerFileName = "owner";

        private static readonly HashSet<string> AllowedCompleteUploadExtensions =
            new(StringComparer.OrdinalIgnoreCase) { "mp4", "mov", "webm", "mkv" };
        #endregion

        #region Properties
        #endregion

        public StorageService(IConfiguration configuration, ILogger<StorageService> logger, IOptions<UploadOptions> uploadOptions)
        {
            _logger = logger;
            _uploadOptions = uploadOptions.Value;
            root = configuration["Storage:RootPath"]
                   ?? throw new InvalidOperationException("Storage:RootPath is not configured");

            _cloudinary = CloudinaryFactory.TryCreate(configuration);
            if (_cloudinary != null)
            {
                _logger.LogInformation(
                    "Cloudinary is configured: lesson videos are uploaded as 'authenticated' assets and reached only through signed links. " +
                    "Images and other files stay public.");
            }
        }

        #region Methods
        public async Task<string> SaveAsync(
            Stream file,
            string fileExtension,
            CancellationToken ct)
        {
            if (_cloudinary != null)
            {
                var ext = fileExtension.StartsWith(".") ? fileExtension : $".{fileExtension}";
                var isImage = new[] { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".svg", ".bmp" }
                    .Contains(ext.ToLower());

                if (isImage)
                {
                    var uploadParams = new ImageUploadParams
                    {
                        File = new FileDescription(Guid.NewGuid().ToString() + ext, file),
                        Folder = "education-platform/images"
                    };
                    var uploadResult = await _cloudinary.UploadAsync(uploadParams, ct);
                    if (uploadResult.Error != null)
                        throw new Exception($"Cloudinary upload failed: {uploadResult.Error.Message}");

                    return uploadResult.SecureUrl.ToString();
                }
                else
                {
                    var uploadParams = new RawUploadParams
                    {
                        File = new FileDescription(Guid.NewGuid().ToString() + ext, file),
                        Folder = "education-platform/raw"
                    };
                    var uploadResult = await _cloudinary.UploadAsync(uploadParams);
                    if (uploadResult.Error != null)
                        throw new Exception($"Cloudinary upload failed: {uploadResult.Error.Message}");

                    return uploadResult.SecureUrl.ToString();
                }
            }

            var now = DateTime.UtcNow;

            var relativePath = Path.Combine(
                now.Year.ToString(),
                now.Month.ToString("D2"),
                $"{Guid.NewGuid()}.{fileExtension.TrimStart('.')}"
            );

            var fullPath = Path.Combine(root, relativePath);

            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

            using var output = File.Create(fullPath);
            await file.CopyToAsync(output, ct);

            return relativePath.Replace("\\", "/");
        }

        public async Task SaveChunkAsync(
            Stream chunk,
            string uploadId,
            int chunkIndex,
            Guid ownerId,
            CancellationToken ct)
        {
            if (!Guid.TryParse(uploadId, out _))
                throw new BadRequestException("Invalid uploadId format");

            if (chunkIndex < 0 || chunkIndex >= _uploadOptions.MaxChunksPerUpload)
                throw new BadRequestException($"Chunk index must be between 0 and {_uploadOptions.MaxChunksPerUpload - 1}.");

            // Known up front only for seekable streams; the copy below enforces the limit for the others too
            var chunkLength = chunk.CanSeek ? chunk.Length : 0;
            if (chunkLength > _uploadOptions.MaxChunkBytes)
                throw new BadRequestException($"A chunk cannot be larger than {_uploadOptions.MaxChunkBytes / 1024 / 1024}MB.");

            var tempDir = Path.Combine(root, "temp", uploadId);
            if (!Directory.Exists(tempDir))
            {
                EnsureNotTooManyOpenUploads(ownerId);
                Directory.CreateDirectory(tempDir);
            }

            await EnsureOwnerAsync(tempDir, ownerId, ct);

            var chunkPath = Path.Combine(tempDir, chunkIndex.ToString());

            // Re-sending a chunk replaces it, so it must not count twice
            var storedBytes = Directory.EnumerateFiles(tempDir)
                .Where(f => !string.Equals(f, chunkPath, StringComparison.Ordinal))
                .Sum(f => new FileInfo(f).Length);
            if (storedBytes + chunkLength > _uploadOptions.MaxTotalBytesPerUpload)
                throw new BadRequestException($"An upload cannot be larger than {_uploadOptions.MaxTotalBytesPerUpload / 1024 / 1024}MB.");

            var allowedBytes = Math.Min(
                _uploadOptions.MaxChunkBytes,
                _uploadOptions.MaxTotalBytesPerUpload - storedBytes);

            var completed = false;
            try
            {
                await using (var output = new FileStream(
                    chunkPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    1024 * 1024,
                    useAsync: true))
                {
                    var buffer = new byte[81920];
                    long written = 0;
                    int read;

                    while ((read = await chunk.ReadAsync(buffer.AsMemory(), ct)) > 0)
                    {
                        written += read;
                        if (written > allowedBytes)
                        {
                            throw new BadRequestException(written > _uploadOptions.MaxChunkBytes
                                ? $"A chunk cannot be larger than {_uploadOptions.MaxChunkBytes / 1024 / 1024}MB."
                                : $"An upload cannot be larger than {_uploadOptions.MaxTotalBytesPerUpload / 1024 / 1024}MB.");
                        }

                        await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    }
                }

                completed = true;
            }
            finally
            {
                // A half-written or oversized chunk must not stay behind and count as stored data
                if (!completed && File.Exists(chunkPath))
                    File.Delete(chunkPath);
            }
        }

        /// <summary>A user can only have a few unfinished uploads at once: abandoned ones are removed after a day.</summary>
        private void EnsureNotTooManyOpenUploads(Guid ownerId)
        {
            var tempRoot = Path.Combine(root, "temp");
            if (!Directory.Exists(tempRoot))
                return;

            var open = 0;
            foreach (var dir in Directory.EnumerateDirectories(tempRoot))
            {
                var markerPath = Path.Combine(dir, OwnerMarkerFileName);
                try
                {
                    if (File.Exists(markerPath)
                        && string.Equals(File.ReadAllText(markerPath).Trim(), ownerId.ToString(), StringComparison.OrdinalIgnoreCase))
                    {
                        open++;
                    }
                }
                catch (IOException)
                {
                    // Being written or removed right now: not counted
                }
            }

            if (open >= _uploadOptions.MaxOpenUploadsPerUser)
                throw new TooManyRequestsException(
                    $"You already have {open} unfinished uploads. Complete or wait for them to expire before starting another.");
        }

        /// <summary>The first chunk claims the upload; every later request must come from the same user.</summary>
        private static async Task EnsureOwnerAsync(string tempDir, Guid ownerId, CancellationToken ct)
        {
            var markerPath = Path.Combine(tempDir, OwnerMarkerFileName);

            if (!File.Exists(markerPath))
            {
                try
                {
                    await using var marker = new FileStream(markerPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                    await marker.WriteAsync(System.Text.Encoding.UTF8.GetBytes(ownerId.ToString()), ct);
                    return;
                }
                catch (IOException)
                {
                    // Another request claimed the upload first: fall through and compare owners
                }
            }

            await AssertOwnerAsync(tempDir, ownerId, ct);
        }

        private static async Task AssertOwnerAsync(string tempDir, Guid ownerId, CancellationToken ct)
        {
            var markerPath = Path.Combine(tempDir, OwnerMarkerFileName);

            // Uploads started before owners were recorded have no marker and stay usable
            if (!File.Exists(markerPath))
                return;

            var owner = (await File.ReadAllTextAsync(markerPath, ct)).Trim();
            if (!string.Equals(owner, ownerId.ToString(), StringComparison.OrdinalIgnoreCase))
                throw new ForbiddenException("This upload belongs to another user.");
        }

        public async Task<string> CompleteUploadAsync(
            string uploadId,
            string extension,
            Guid ownerId,
            CancellationToken ct)
        {
            if (!Guid.TryParse(uploadId, out _))
                throw new BadRequestException("Invalid uploadId format");

            var normalizedExtension = extension.TrimStart('.');
            if (!AllowedCompleteUploadExtensions.Contains(normalizedExtension))
                throw new BadRequestException("Invalid or unsupported file extension.");

            var tempDir = Path.Combine(root, "temp", uploadId);

            if (!Directory.Exists(tempDir))
                throw new NotFoundException("Upload not found");

            await AssertOwnerAsync(tempDir, ownerId, ct);

            // Chunks are joined in index order, so a gap would silently produce a corrupt video: refuse it instead
            var chunkIndexes = Directory
                .EnumerateFiles(tempDir)
                .Select(f => Path.GetFileName(f))
                .Where(name => int.TryParse(name, out _))
                .Select(int.Parse)
                .OrderBy(i => i)
                .ToList();

            if (chunkIndexes.Count == 0)
                throw new BadRequestException("No chunks were uploaded.");

            for (var expected = 0; expected < chunkIndexes.Count; expected++)
            {
                if (chunkIndexes[expected] != expected)
                    throw new BadRequestException($"Chunk {expected} is missing, the upload cannot be completed.");
            }

            var finalRelativePath = Path.Combine(
                "videos",
                // Not the uploadId: the client picks that, and could pick the name of somebody else's video
                $"{Guid.NewGuid()}.{normalizedExtension}"
            );

            var finalFullPath = Path.Combine(root, finalRelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(finalFullPath)!);

            await using var output = new FileStream(
                finalFullPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                1024 * 1024,
                true
            );

            var chunks = Directory
                .EnumerateFiles(tempDir)
                .Select(f => new { Path = f, FileName = Path.GetFileName(f) })
                .Where(x => int.TryParse(x.FileName, out _))
                .OrderBy(x => int.Parse(x.FileName))
                .Select(x => x.Path);

            foreach (var chunk in chunks)
            {
                await using var input = File.OpenRead(chunk);
                await input.CopyToAsync(output, ct);
            }

            // Close the assembled file: it is uploaded (opened again) below, which a held-open write lock would block
            await output.DisposeAsync();

            if (_cloudinary == null)
            {
                // Local storage: the assembled file is the result, so the chunks are no longer needed
                Directory.Delete(tempDir, true);
            }

            if (_cloudinary != null)
            {
                // Upload the completed file to Cloudinary
                var uploadParams = new VideoUploadParams
                {
                    File = new FileDescription(finalFullPath),
                    Folder = "education-platform/videos",
                    // Not public: the only way to watch it is a link signed by this API (see CloudinaryMediaUrlSigner)
                    Type = CloudinaryVideoUrl.DeliveryType,
                    Transformation = new Transformation().Quality("auto").FetchFormat("auto")
                };

                VideoUploadResult uploadResult;
                try
                {
                    uploadResult = await _cloudinary.UploadAsync(uploadParams, ct);
                }
                catch
                {
                    // The chunks stay, so the teacher can complete the upload again instead of sending the video twice
                    DeleteIfExists(finalFullPath);
                    throw;
                }

                // The assembled copy is not needed any more, whatever the outcome
                DeleteIfExists(finalFullPath);

                if (uploadResult.Error != null)
                    throw new Exception($"Cloudinary video upload failed: {uploadResult.Error.Message}");

                // Only now is the video safe elsewhere, so the chunks can go
                Directory.Delete(tempDir, true);

                return uploadResult.SecureUrl.ToString();
            }

            return finalRelativePath.Replace("\\", "/");
        }

        private static void DeleteIfExists(string path)
        {
            if (File.Exists(path))
                File.Delete(path);
        }

        public async Task<string> GetTranscriptFromVideoAsync(
            string videoRelativePath,
            CancellationToken ct)
        {
            // Change extension to .txt
            var transcriptRelativePath = Path.ChangeExtension(videoRelativePath, ".txt");

            var fullPath = GetFullPath(transcriptRelativePath);

            if (!File.Exists(fullPath))
                throw new FileNotFoundException("Transcript not found", transcriptRelativePath);

            using var reader = new StreamReader(fullPath);
            return await reader.ReadToEndAsync(ct);
        }

        public string GetFullPath(string relativePath)
        {
            if (relativePath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                relativePath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return relativePath;
            }
            return Path.Combine(root, relativePath.Replace("/", Path.DirectorySeparatorChar.ToString()));
        }

        public async Task DeleteAsync(string relativePath)
        {
            if (relativePath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                relativePath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (_cloudinary != null)
                {
                    try
                    {
                        var uri = new Uri(relativePath);
                        var segments = uri.Segments;

                        int uploadIndex = -1;
                        for (int i = 0; i < segments.Length; i++)
                        {
                            var name = segments[i].Trim('/');
                            if (name.Equals("upload", StringComparison.OrdinalIgnoreCase)
                                || name.Equals(CloudinaryVideoUrl.DeliveryType, StringComparison.OrdinalIgnoreCase))
                            {
                                uploadIndex = i;
                                break;
                            }
                        }

                        if (uploadIndex != -1 && uploadIndex + 1 < segments.Length)
                        {
                            int startIndex = uploadIndex + 1;
                            // Signed delivery URLs carry a signature segment: s--xxxxxxxx--
                            if (segments[startIndex].StartsWith("s--", StringComparison.Ordinal))
                            {
                                startIndex++;
                            }
                            if (segments[startIndex].StartsWith("v") && segments[startIndex].Length > 1 && char.IsDigit(segments[startIndex][1]))
                            {
                                startIndex++;
                            }

                            var publicIdWithExtension = string.Join("", segments.Skip(startIndex)).Trim('/');
                            var lastDot = publicIdWithExtension.LastIndexOf('.');
                            var publicId = lastDot != -1 ? publicIdWithExtension.Substring(0, lastDot) : publicIdWithExtension;

                            var isAuthenticated = segments[uploadIndex].Trim('/').Equals(CloudinaryVideoUrl.DeliveryType, StringComparison.OrdinalIgnoreCase);
                            var isVideo = relativePath.Contains("/video/upload/") || relativePath.Contains("/video/authenticated/");
                            var isRaw = relativePath.Contains("/raw/upload/");
                            var resourceType = isVideo ? ResourceType.Video : (isRaw ? ResourceType.Raw : ResourceType.Image);

                            var deletionParams = new DeletionParams(publicId)
                            {
                                ResourceType = resourceType
                            };
                            if (isAuthenticated)
                                deletionParams.Type = CloudinaryVideoUrl.DeliveryType;
                            await _cloudinary.DestroyAsync(deletionParams);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "[Storage] Failed to delete Cloudinary resource {RelativePath}", relativePath);
                    }
                }
                return;
            }

            var fullPath = GetFullPath(relativePath);
            if (System.IO.File.Exists(fullPath))
            {
                System.IO.File.Delete(fullPath);
            }
        }
        #endregion
    }
}


