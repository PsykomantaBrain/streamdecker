using StreamDecker.App.Imaging;
using StreamDecker.Core.Editing;

namespace StreamDecker.App.ViewModels;

/// <summary>State shared by every editor tab and the inspector.</summary>
public sealed class EditorServices
{
    public KeyImageCache Images { get; } = new();

    /// <summary>Replaced whenever the store is reloaded.</summary>
    public EditSession? Session { get; set; }

    public ClipboardPayload? Clipboard { get; set; }
}
