using System;
using System.IO;

namespace EpisodeCompass.Badges
{
    /// <summary>
    /// Identifies an image file from its first bytes, never by its extension and without decoding it, so files in a
    /// format with a vulnerable decoder (such as WebP, CVE-2023-4863) are only looked at, not opened as images.
    /// </summary>
    internal static class ArtworkFormat
    {
        public const string Jpeg = "JPEG";
        public const string Png = "PNG";
        public const string Unknown = "unknown";
        private const int HeaderLength = 16;

        public static bool CanBadge(string format) => format == Jpeg || format == Png;

        /// <summary>The format of a local file, or null when there is no readable local file at that path.</summary>
        public static string Detect(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var header = new byte[HeaderLength];
            int read;
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    read = stream.Read(header, 0, header.Length);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return null;
            }
            return Detect(header, read);
        }

        internal static string Detect(byte[] h, int length)
        {
            bool At(int offset, string ascii)
            {
                if (length < offset + ascii.Length) return false;
                for (var i = 0; i < ascii.Length; i++)
                    if (h[offset + i] != ascii[i]) return false;
                return true;
            }

            if (length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return Jpeg;
            if (length >= 8 && h[0] == 0x89 && At(1, "PNG\r\n\x1A\n")) return Png;
            if (At(0, "RIFF") && At(8, "WEBP")) return "WebP";
            if (At(0, "GIF87a") || At(0, "GIF89a")) return "GIF";
            if (At(0, "BM")) return "BMP";
            if (At(0, "II*\0") || At(0, "MM\0*")) return "TIFF";
            if (At(4, "ftyp"))
            {
                if (At(8, "avif") || At(8, "avis")) return "AVIF";
                if (At(8, "heic") || At(8, "heix") || At(8, "heim") || At(8, "heis") || At(8, "hevc") || At(8, "mif1"))
                    return "HEIF";
            }
            if (length >= 2 && h[0] == 0xFF && h[1] == 0x0A) return "JPEG XL";
            if (At(4, "JXL ")) return "JPEG XL";
            return Unknown;
        }
    }
}
