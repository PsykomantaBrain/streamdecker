using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using StreamDecker.App.Imaging;
using StreamDecker.Core.Model;

namespace StreamDecker.App.ViewModels;

/// <summary>
/// Edits the appearance of the selected keys. With several keys selected a field shows a value only
/// when they all share it, and an edit applies to every one of them.
/// </summary>
public partial class InspectorViewModel : ObservableObject
{
    // Plugin settings can embed whole images as base64; longer strings are shortened for display.
    const int MaxDisplayedStringLength = 160;

    static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    readonly EditorServices services;
    IReadOnlyList<KeyAction> keys = [];
    int stateIndex;

    public InspectorViewModel(EditorServices services) => this.services = services;

    public Action<string>? ReportError { get; set; }

    public IReadOnlyList<string> Alignments { get; } = ["top", "middle", "bottom"];

    public IReadOnlyList<string> ColorPresets { get; } =
        ["#ffffff", "#000000", "#ff3b30", "#ff9500", "#ffcc00", "#34c759", "#00c7be", "#0a84ff", "#bf5af2", "#8e8e93"];

    public void SetSelection(IReadOnlyList<KeyAction> selected)
    {
        keys = selected;
        stateIndex = Math.Clamp(stateIndex, 0, Math.Max(0, StateCount - 1));
        OnPropertyChanged(string.Empty);
    }

    public bool HasKeys => keys.Count > 0;
    public bool IsSingle => keys.Count == 1;

    public string Heading => keys.Count switch
    {
        0 => "",
        1 => keys[0].Name,
        _ => $"{keys.Count} keys selected",
    };

    public string Details
    {
        get
        {
            if (keys.Count == 0)
                return "";
            if (keys.Count == 1)
            {
                var key = keys[0];
                var plugin = key.PluginName.Length > 0 ? $" · {key.PluginName}" : "";
                return $"{key.Uuid}{plugin} · column {key.Column + 1}, row {key.Row + 1}";
            }
            var kinds = keys.Select(k => k.Uuid).Distinct().Count();
            return kinds == 1 ? keys[0].Uuid : $"{kinds} different actions";
        }
    }

    public int StateCount => keys.Count == 0 ? 0 : keys.Max(k => k.States?.Count ?? 0);
    public bool HasMultipleStates => StateCount > 1;
    public IReadOnlyList<string> StateOptions => [.. Enumerable.Range(1, StateCount).Select(i => $"State {i}")];

    public int StateIndex
    {
        get => stateIndex;
        set
        {
            if (value < 0 || value == stateIndex)
                return;
            stateIndex = value;
            OnPropertyChanged(string.Empty);
        }
    }

    IEnumerable<JsonObject> EditedStates =>
        keys.Select(k => k.States is { } states && stateIndex < states.Count ? states[stateIndex] as JsonObject : null)
            .Where(s => s is not null)!;

    public string Title
    {
        get => Common(s => Text(s["Title"])) ?? "";
        set
        {
            if (value != Title || TitleIsMixed)
                Set("Title", value);
        }
    }

    public bool TitleIsMixed => HasKeys && Common(s => Text(s["Title"])) is null;
    public string TitleMixedHint => TitleIsMixed ? "(different values)" : "";

    public bool? ShowTitle
    {
        get => CommonBool("ShowTitle", defaultValue: true);
        set
        {
            if (value is { } show)
                Set("ShowTitle", show);
        }
    }

    public string FontSize
    {
        get => Common(s => s["FontSize"]?.ToString() ?? "") ?? "";
        set
        {
            if (value == FontSize || !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var size) || size is < 1 or > 200)
                return;
            Set("FontSize", size == Math.Floor(size) ? JsonValue.Create((int)size) : JsonValue.Create(size));
        }
    }

    public string? Alignment
    {
        get => Common(s => Text(s["TitleAlignment"])) is { Length: > 0 } alignment ? alignment : null;
        set
        {
            if (value is not null && value != Alignment)
                Set("TitleAlignment", value);
        }
    }

    public string TitleColor
    {
        get => Common(s => Text(s["TitleColor"])) ?? "";
        set
        {
            if (value != TitleColor && IsColor(value))
                Set("TitleColor", value.ToLowerInvariant());
        }
    }

    public Brush TitleColorBrush
    {
        get
        {
            try
            {
                return TitleColor.Length > 0 ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(TitleColor)) : Brushes.Transparent;
            }
            catch (FormatException)
            {
                return Brushes.Transparent;
            }
        }
    }

    public bool? Bold
    {
        get => Common(s => (bool?)FontStyleNames.IsBold(Text(s["FontStyle"])));
        set
        {
            if (value is { } bold)
                Set("FontStyle", FontStyleNames.Compose(bold, Italic ?? false));
        }
    }

    public bool? Italic
    {
        get => Common(s => (bool?)FontStyleNames.IsItalic(Text(s["FontStyle"])));
        set
        {
            if (value is { } italic)
                Set("FontStyle", FontStyleNames.Compose(Bold ?? false, italic));
        }
    }

    public bool? Underline
    {
        get => CommonBool("FontUnderline", defaultValue: false);
        set
        {
            if (value is { } underline)
                Set("FontUnderline", underline);
        }
    }

    public string ImageSummary
    {
        get
        {
            var images = EditedStates.Select(s => Text(s["Image"])).Distinct().ToList();
            return images.Count switch
            {
                0 => "",
                1 => images[0].Length > 0 ? Path.GetFileName(images[0]) : "No custom image",
                _ => "Different images",
            };
        }
    }

    [RelayCommand]
    void PickColor(string color) => TitleColor = color;

    [RelayCommand]
    void ChooseImage()
    {
        if (keys.Count == 0 || services.Session is not { } session)
            return;

        var dialog = new OpenFileDialog { Filter = KeyImageImporter.FileFilter, Title = "Choose key image" };
        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var (image, extension) = KeyImageImporter.Import(dialog.FileName);
            session.SetImage(keys, stateIndex, image, extension);
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException
                                      or System.Runtime.InteropServices.COMException or FileFormatException)
        {
            ReportError?.Invoke($"That file could not be read as an image.\n\n{e.Message}");
        }
    }

    [RelayCommand]
    void ClearImage() => Set("Image", null);

    public string SettingsText
    {
        get
        {
            if (keys.Count != 1)
                return keys.Count == 0 ? "" : "Select a single key to see its settings.";
            return keys[0].Settings is { } settings ? Shortened(settings)!.ToJsonString(Indented) : "null";
        }
    }

    void Set(string name, JsonNode? value)
    {
        if (keys.Count > 0)
            services.Session?.SetStateProperty(keys, stateIndex, name, value);
    }

    /// <summary>The value shared by the edited state of every selected key, or default when they differ.</summary>
    T? Common<T>(Func<JsonObject, T> read)
    {
        var first = true;
        T? common = default;
        foreach (var state in EditedStates)
        {
            var value = read(state);
            if (first)
            {
                common = value;
                first = false;
            }
            else if (!EqualityComparer<T>.Default.Equals(common, value))
            {
                return default;
            }
        }
        return common;
    }

    bool? CommonBool(string name, bool defaultValue) =>
        Common(s => (bool?)(s[name] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : defaultValue));

    static string Text(JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : "";

    static bool IsColor(string value) =>
        value.Length is 7 or 9 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);

    static JsonNode? Shortened(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                var objectCopy = new JsonObject();
                foreach (var (name, child) in obj)
                    objectCopy[name] = Shortened(child);
                return objectCopy;
            case JsonArray array:
                var arrayCopy = new JsonArray();
                foreach (var child in array)
                    arrayCopy.Add(Shortened(child));
                return arrayCopy;
            case JsonValue value when value.TryGetValue<string>(out var s) && s.Length > MaxDisplayedStringLength:
                return JsonValue.Create($"{s[..MaxDisplayedStringLength]}… ({s.Length:N0} characters)");
            default:
                return node?.DeepClone();
        }
    }
}
