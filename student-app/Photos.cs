using Android.Graphics;
using AFile = Java.IO.File;

namespace SenGen.StudentApp;

internal static class Photos
{
    private const int LongestSide = 1920;

    /// <summary>
    /// Shrinks a photo just taken. Phone cameras make files larger than SEN-GEN's 5 MB limit, and a
    /// journal photo does not need that detail. Also turns it upright and drops its location.
    /// </summary>
    public static void Shrink(AFile file)
    {
        using var bitmap = ImageDecoder.DecodeBitmap(ImageDecoder.CreateSource(file), new FitWithin());
        using var target = System.IO.File.Create(file.AbsolutePath);
        bitmap.Compress(Bitmap.CompressFormat.Jpeg!, 85, target);
        bitmap.Recycle();
    }

    private sealed class FitWithin : Java.Lang.Object, ImageDecoder.IOnHeaderDecodedListener
    {
        public void OnHeaderDecoded(ImageDecoder decoder, ImageDecoder.ImageInfo info, ImageDecoder.Source source)
        {
            decoder.Allocator = ImageDecoderAllocator.Software;
            var size = info.Size;
            var scale = (double)LongestSide / Math.Max(size.Width, size.Height);
            if (scale < 1) decoder.SetTargetSize((int)(size.Width * scale), (int)(size.Height * scale));
        }
    }
}
