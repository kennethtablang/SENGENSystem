using Microsoft.AspNetCore.Http;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Common.Files
{
    /// <summary>
    /// The one upload rule for the OJT and Clearance subsystems (SH-06): PDF, JPEG or PNG only, up
    /// to a set size, with the type taken from the bytes — a renamed .exe is refused even if the
    /// browser calls it image/png.
    /// </summary>
    internal static class FileUploads
    {
        /// <summary>The size cap for any one file. A phone photo of a signed DTR fits comfortably.</summary>
        public const int MaxBytes = 5 * 1024 * 1024;

        public const string AllowedLabel = "PDF, JPG or PNG";

        /// <summary>
        /// Reads and validates an upload. Returns the file to store, or the sentence to refuse with.
        /// </summary>
        public static async Task<(StoredFile? File, string? Error)> ReadAsync(
            IFormFile? upload, Guid uploadedBy, CancellationToken ct, bool imagesOnly = false, bool sensitive = false, int maxBytes = MaxBytes)
        {
            if (upload is null || upload.Length == 0)
            {
                return (null, "Choose a file to upload.");
            }
            if (upload.Length > maxBytes)
            {
                return (null, $"That file is too large ({maxBytes / (1024 * 1024)} MB max).");
            }

            await using var stream = upload.OpenReadStream();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct);
            var bytes = buffer.ToArray();

            var type = Sniff(bytes);
            if (type is null || (imagesOnly && type == "application/pdf"))
            {
                return (null, imagesOnly
                    ? "Only JPG or PNG pictures can be attached here."
                    : $"Only {AllowedLabel} files can be uploaded.");
            }

            var name = Path.GetFileName(upload.FileName ?? "file");
            if (name.Length > 200) name = name[^200..];
            if (string.IsNullOrWhiteSpace(name)) name = "file";

            return (new StoredFile
            {
                FileName = name,
                ContentType = type,
                SizeBytes = bytes.LongLength,
                Content = bytes,
                UploadedByUserId = uploadedBy,
                IsSensitive = sensitive
            }, null);
        }

        /// <summary>application/pdf, image/jpeg, image/png — or null for anything else.</summary>
        public static string? Sniff(byte[] bytes)
        {
            if (bytes.Length >= 5 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46 && bytes[4] == 0x2D)
            {
                return "application/pdf"; // %PDF-
            }
            if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            {
                return "image/jpeg";
            }
            if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
                && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
            {
                return "image/png";
            }
            return null;
        }
    }
}
