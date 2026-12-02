using System.Text.Json;
using System.Text.Json.Nodes;

namespace StreamDecker.Core.Model;

/// <summary>One action placed on a page, wrapping its manifest object so unknown fields are preserved.</summary>
public sealed class KeyAction
{
    public const string OpenFolderUuid = "com.elgato.streamdeck.profile.openchild";
    public const string BackToParentUuid = "com.elgato.streamdeck.profile.backtoparent";

    public KeyAction(Page page, string controllerType, int column, int row, JsonObject json)
    {
        Page = page;
        ControllerType = controllerType;
        Column = column;
        Row = row;
        Json = json;
    }

    public Page Page { get; }

    /// <summary>"Keypad" or "Encoder".</summary>
    public string ControllerType { get; }

    public int Column { get; }
    public int Row { get; }
    public JsonObject Json { get; }

    public string Uuid => Text(Json["UUID"]);
    public string Name => Text(Json["Name"]);
    public string PluginName => Text((Json["Plugin"] as JsonObject)?["Name"]);
    public JsonNode? Settings => Json["Settings"];

    public int StateIndex => Json["State"] is JsonValue v && v.TryGetValue<int>(out var i) ? i : 0;

    public JsonArray? States => Json["States"] as JsonArray;

    /// <summary>The state shown on the key; falls back to the first state when the index is out of range.</summary>
    public JsonObject? CurrentState
    {
        get
        {
            if (States is not { Count: > 0 } states)
                return null;
            var index = StateIndex;
            return (index >= 0 && index < states.Count ? states[index] : states[0]) as JsonObject;
        }
    }

    public string Title => Text(CurrentState?["Title"]);
    public bool ShowTitle => CurrentState?["ShowTitle"] is not JsonValue v || !v.TryGetValue<bool>(out var show) || show;
    public string TitleAlignment => Text(CurrentState?["TitleAlignment"]);
    public string TitleColor => Text(CurrentState?["TitleColor"]);
    public string FontFamily => Text(CurrentState?["FontFamily"]);
    public string FontStyle => Text(CurrentState?["FontStyle"]);
    public bool FontUnderline => CurrentState?["FontUnderline"] is JsonValue v && v.TryGetValue<bool>(out var underline) && underline;

    /// <summary>Points, as shown in the Stream Deck title editor. Some plugins store it as a string.</summary>
    public double? FontSize
    {
        get
        {
            if (CurrentState?["FontSize"] is not JsonValue value)
                return null;
            // Going through text covers numbers of any backing type as well as numeric strings.
            var text = value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString();
            return double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var size) ? size : null;
        }
    }

    /// <summary>Absolute path of the current state's image, or null when the state has none.</summary>
    public string? ImagePath
    {
        get
        {
            var relative = Text(CurrentState?["Image"]);
            return relative.Length == 0 ? null : Path.GetFullPath(Path.Combine(Page.FolderPath, relative));
        }
    }

    /// <summary>Page id this key opens when it is a folder action.</summary>
    public string? FolderTargetId =>
        Uuid == OpenFolderUuid && Settings is JsonObject settings ? Text(settings["ProfileUUID"]) is { Length: > 0 } id ? id : null : null;

    static string Text(JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : "";
}
