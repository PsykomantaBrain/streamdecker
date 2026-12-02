using System.Globalization;
using System.Text.Json.Nodes;
using StreamDecker.Core.Editing;

namespace StreamDecker.Core.Model;

/// <summary>A page or folder of a profile: one <c>Profiles\&lt;ID&gt;</c> directory.</summary>
public sealed class Page
{
    public const string KeypadController = "Keypad";

    readonly List<Page> folders = [];

    public Page(Profile profile, string id, string folderPath, JsonObject manifest, byte[]? baselineBytes)
    {
        Profile = profile;
        Id = id;
        FolderPath = folderPath;
        Manifest = manifest;
        BaselineBytes = baselineBytes;
    }

    public Profile Profile { get; }

    /// <summary>Upper-case GUID, as used for the directory name.</summary>
    public string Id { get; }

    public string FolderPath { get; }
    public string ManifestPath => Path.Combine(FolderPath, "manifest.json");

    /// <summary>Replaced wholesale by undo and redo; do not cache nodes from it across edits.</summary>
    public JsonObject Manifest { get; internal set; }

    /// <summary>Manifest bytes as last read from or written to disk; null for a page that exists only in memory.</summary>
    public byte[]? BaselineBytes { get; internal set; }

    public string Name => Manifest["Name"] is JsonValue v && v.TryGetValue<string>(out var name) ? name : "";

    /// <summary>The page whose folder action opens this one; null for top-level pages.</summary>
    public Page? Parent { get; internal set; }

    /// <summary>The key on <see cref="Parent"/> that opens this folder.</summary>
    public KeyAction? Opener { get; internal set; }

    public IReadOnlyList<Page> Folders => folders;

    internal void ClearLinks()
    {
        folders.Clear();
        Parent = null;
        Opener = null;
    }

    internal void AddFolder(Page child) => folders.Add(child);

    public IEnumerable<KeyAction> Actions(string controllerType = KeypadController)
    {
        if (ControllerActions(controllerType) is not { } actions)
            yield break;

        foreach (var (slot, value) in actions)
        {
            if (value is JsonObject json && TryParseSlot(slot, out var column, out var row))
                yield return new KeyAction(this, controllerType, column, row, json);
        }
    }

    public KeyAction? ActionAt(int column, int row) =>
        ControllerActions(KeypadController)?[Slot(column, row)] is JsonObject json
            ? new KeyAction(this, KeypadController, column, row, json)
            : null;

    /// <summary>Places, replaces or (with null) removes the keypad action at a slot.</summary>
    internal void SetAction(int column, int row, JsonObject? json)
    {
        var controller = Controller(KeypadController)
            ?? throw new InvalidOperationException($"Page {Id} has no keypad controller.");
        var actions = controller["Actions"] as JsonObject;
        var slot = Slot(column, row);

        if (json is null)
        {
            if (actions is null)
                return;
            actions.Remove(slot);
            // The Stream Deck app writes an empty keypad as null.
            if (actions.Count == 0)
                controller["Actions"] = null;
            return;
        }

        if (actions is null)
            controller["Actions"] = actions = new JsonObject();
        JsonEdit.SetSorted(actions, slot, json);
    }

    JsonObject? ControllerActions(string controllerType) => Controller(controllerType)?["Actions"] as JsonObject;

    JsonObject? Controller(string controllerType) =>
        (Manifest["Controllers"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(c => (string?)c["Type"] == controllerType);

    public static string Slot(int column, int row) =>
        string.Create(CultureInfo.InvariantCulture, $"{column},{row}");

    /// <summary>Parses a "col,row" action key.</summary>
    public static bool TryParseSlot(string slot, out int column, out int row)
    {
        column = row = 0;
        var comma = slot.IndexOf(',');
        return comma > 0
            && int.TryParse(slot.AsSpan(0, comma), NumberStyles.None, CultureInfo.InvariantCulture, out column)
            && int.TryParse(slot.AsSpan(comma + 1), NumberStyles.None, CultureInfo.InvariantCulture, out row);
    }
}
