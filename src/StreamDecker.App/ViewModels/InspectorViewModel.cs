using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using StreamDecker.Core.Model;

namespace StreamDecker.App.ViewModels;

/// <summary>Read-only details of the selected key.</summary>
public partial class InspectorViewModel : ObservableObject
{
    // Plugin settings can embed whole images as base64; longer strings are shortened for display.
    const int MaxDisplayedStringLength = 160;

    static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKey), nameof(Heading), nameof(ActionUuid), nameof(PluginName), nameof(Position),
        nameof(Title), nameof(StateSummary), nameof(ImageFile), nameof(SettingsText))]
    public partial KeyAction? Key { get; set; }

    public bool HasKey => Key is not null;
    public string Heading => Key?.Name ?? "";
    public string ActionUuid => Key?.Uuid ?? "";
    public string PluginName => Key?.PluginName ?? "";
    public string Position => Key is null ? "" : $"Column {Key.Column + 1}, row {Key.Row + 1}";
    public string Title => Key?.Title ?? "";

    public string StateSummary =>
        Key?.States is { } states ? $"{Math.Min(Key.StateIndex + 1, states.Count)} of {states.Count}" : "";

    public string ImageFile => Key?.ImagePath is { } path ? Path.GetFileName(path) : "(none)";

    public string SettingsText
    {
        get
        {
            if (Key?.Settings is not { } settings)
                return Key is null ? "" : "null";
            return Shortened(settings)!.ToJsonString(Indented);
        }
    }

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
