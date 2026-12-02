using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StreamDecker.App.Imaging;

/// <summary>Decodes key images once per file version. UI thread only.</summary>
public sealed class KeyImageCache
{
    // Largest size a key is drawn at; 2x the 72-unit key canvas.
    const int DecodePixels = 144;

    readonly Dictionary<string, (DateTime Written, ImageSource? Image)> cache = new(StringComparer.OrdinalIgnoreCase);

    public ImageSource? Get(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return null;

        var written = File.GetLastWriteTimeUtc(path);
        if (cache.TryGetValue(path, out var hit) && hit.Written == written)
            return hit.Image;

        var image = Decode(path);
        cache[path] = (written, image);
        return image;
    }

    public void Clear() => cache.Clear();

    static ImageSource? Decode(string path)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            // OnLoad releases the file handle; the Stream Deck app must stay free to rewrite its images.
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.DecodePixelWidth = DecodePixels;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException
                                      or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
