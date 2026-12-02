using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using StreamDecker.Core.Editing;

namespace StreamDecker.App.Imaging;

public static class KeyImageImporter
{
    // The largest key image the Stream Deck app itself stores (2x of a 144 px XL key).
    const int MaxPixels = 288;

    public const string FileFilter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp|All files|*.*";

    /// <summary>Reads an image file for use on a key. Animated GIFs are kept as they are; everything else becomes a PNG no larger than 288 px.</summary>
    public static (PendingImage Image, string Extension) Import(string path)
    {
        if (Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase))
            return (PendingImage.FromBytes(File.ReadAllBytes(path)), ".gif");

        using var stream = File.OpenRead(path);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
        BitmapSource source = frame;

        var largest = Math.Max(frame.PixelWidth, frame.PixelHeight);
        if (largest > MaxPixels)
        {
            var scale = (double)MaxPixels / largest;
            source = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var output = new MemoryStream();
        encoder.Save(output);
        return (PendingImage.FromBytes(output.ToArray()), ".png");
    }
}
