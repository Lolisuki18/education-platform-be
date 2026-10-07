using System;
using System.IO;
using Application.Exceptions;

namespace Application.Helpers
{
    /// <summary>
    /// Checks of uploaded files, by what is inside them and not only by what their name claims. The platform
    /// accepts two kinds of upload: pictures (thumbnails, complaint evidence) and lesson videos.
    /// </summary>
    public static class FileValidator
    {
        private const long MaxImageSize = 10 * 1024 * 1024; // 10MB

        /// <summary>
        /// A picture that will be shown to other people (course thumbnail, complaint evidence): a JPEG or a PNG,
        /// whose first bytes really are one. Everything else (a PDF, an archive, a script renamed to .jpg) is refused.
        /// </summary>
        public static void ValidateImage(Stream? stream, long length, string extension)
        {
            if (stream == null || length == 0)
                return;

            if (length > MaxImageSize)
                throw new BadRequestException($"An image cannot be larger than {MaxImageSize / 1024 / 1024}MB.");

            var ext = extension.Trim().ToLowerInvariant();
            if (!ext.StartsWith('.'))
                ext = "." + ext;

            var isJpeg = ext is ".jpg" or ".jpeg";
            var isPng = ext == ".png";
            if (!isJpeg && !isPng)
                throw new BadRequestException("The image must be a .jpg, .jpeg or .png file.");

            if (!stream.CanSeek)
                return;

            var position = stream.Position;
            var header = new byte[4];
            var bytesRead = stream.Read(header, 0, header.Length);
            stream.Position = position;

            var looksJpeg = bytesRead >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
            var looksPng = bytesRead >= 4 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47;

            if ((isJpeg && !looksJpeg) || (isPng && !looksPng))
                throw new BadRequestException("The file content does not match its image type.");
        }

        /// <summary>
        /// One chunk of a video upload. Only the first chunk starts with a file header, every later one is plain
        /// video data, so the signature is checked on chunk 0 alone. The name of the chunk is not used (chunks are
        /// stored by index and the extension is given when the upload is completed), so it is not checked either.
        /// </summary>
        public static void ValidateVideoChunk(Stream? stream, long length, int index)
        {
            if (stream == null || length == 0)
                throw new BadRequestException("Empty chunk");

            if (index != 0 || !stream.CanSeek)
                return;

            var position = stream.Position;
            var header = new byte[8];
            var bytesRead = stream.Read(header, 0, header.Length);
            stream.Position = position;

            if (!LooksLikeVideo(header, bytesRead))
                throw new BadRequestException("File content is not a supported video (mp4, mov, webm or mkv).");
        }

        private static bool LooksLikeVideo(byte[] header, int bytesRead)
        {
            if (bytesRead < 8)
                return false;

            // MP4 / QuickTime: 'ftyp' at offset 4
            var isoBaseMedia = header[4] == 0x66 && header[5] == 0x74 && header[6] == 0x79 && header[7] == 0x70;

            // WebM / Matroska: EBML header 1A 45 DF A3
            var ebml = header[0] == 0x1A && header[1] == 0x45 && header[2] == 0xDF && header[3] == 0xA3;

            return isoBaseMedia || ebml;
        }
    }
}
