using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Common.Files
{
    /// <summary>
    /// A scanned paper of several pages: either one PDF from a scanner, or a photo of each page, which
    /// are joined into one PDF in the order they were chosen.
    /// </summary>
    internal static class PagedUpload
    {
        public const int MaxPages = 20;

        /// <summary>For the whole paper. Larger than one file's limit: a scanner's PDF of ten pages is often over 5 MB.</summary>
        public const int MaxBytes = 15 * 1024 * 1024;

        public static async Task<(StoredFile? File, string? Error)> ReadAsync(IFormFileCollection uploads, Guid uploadedBy, string name, CancellationToken ct)
        {
            if (uploads.Count == 0) return (null, "Choose the scanned MOA: one PDF, or a photo of each page.");
            if (uploads.Count > MaxPages) return (null, $"Choose up to {MaxPages} pages.");
            if (uploads.Sum(f => f.Length) > MaxBytes) return (null, $"These files are too large together ({MaxBytes / (1024 * 1024)} MB max).");

            var pages = new List<StoredFile>();
            foreach (var upload in uploads)
            {
                var (page, error) = await FileUploads.ReadAsync(upload, uploadedBy, ct, maxBytes: MaxBytes);
                if (error is not null) return (null, uploads.Count == 1 ? error : $"{Path.GetFileName(upload.FileName)}: {error}");
                pages.Add(page!);
            }
            if (pages.Count == 1) return (pages[0], null);
            if (pages.Any(p => p.ContentType == "application/pdf")) return (null, "Choose one PDF, or photos of the pages, not both.");

            byte[] content;
            try
            {
                content = Join(pages);
            }
            catch (Exception e) when (e is QuestPDF.Drawing.Exceptions.DocumentComposeException or QuestPDF.Drawing.Exceptions.DocumentDrawingException or ArgumentException)
            {
                return (null, "One of the photos cannot be read. Take it again, or upload a PDF.");
            }
            return (new StoredFile
            {
                FileName = $"{name}.pdf",
                ContentType = "application/pdf",
                SizeBytes = content.LongLength,
                Content = content,
                UploadedByUserId = uploadedBy
            }, null);
        }

        private static byte[] Join(List<StoredFile> pages)
        {
            var images = pages.Select(p => (Image: Image.FromBinaryData(p.Content), Landscape: IsLandscape(p.Content))).ToList();
            return Document.Create(c =>
            {
                foreach (var (image, landscape) in images)
                {
                    c.Page(page =>
                    {
                        page.Size(landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
                        page.Margin(0);
                        // The photos were already reduced on the phone; keep them as sharp as they came.
                        page.Content().AlignCenter().AlignMiddle().Image(image).FitArea().UseOriginalImage();
                    });
                }
            }).GeneratePdf();
        }

        /// <summary>Whether a PNG or JPEG is wider than tall, read from its header; false when it cannot be told.</summary>
        internal static bool IsLandscape(byte[] b)
        {
            int At(int i) => (b[i] << 8) | b[i + 1];
            if (b.Length >= 24 && b[0] == 0x89) return ((At(16) << 16) | At(18)) > ((At(20) << 16) | At(22));

            // JPEG: walk the segments to the frame header, which holds the height, then the width.
            for (var i = 2; i + 8 < b.Length && b[i] == 0xFF;)
            {
                var marker = b[i + 1];
                if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) return At(i + 7) > At(i + 5);
                i += 2 + At(i + 2);
            }
            return false;
        }
    }
}
