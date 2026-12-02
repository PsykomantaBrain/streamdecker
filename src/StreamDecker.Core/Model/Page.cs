using System.Globalization;
using System.Text.Json.Nodes;

namespace StreamDecker.Core.Model;

/// <summary>A page or folder of a profile: one <c>Profiles\&lt;ID&gt;</c> directory.</summary>
public sealed class Page
{
    readonly List<Page> folders = [];

    public Page(Profile profile, string id, string folderPath, JsonObject manifest)
    {
        Profile = profile;
        Id = id;
        FolderPath = folderPath;
        Manifest = manifest;
    }

    public Profile Profile { get; }

    /// <summary>Upper-case GUID, as used for the directory name.</summary>
    public string Id { get; }

    public string FolderPath { get; }
    public string ManifestPath => Path.Combine(FolderPath, "manifest.json");
    public JsonObject Manifest { get; }

    public string Name => Manifest["Name"] is JsonValue v && v.TryGetValue<string>(out var name) ? name : "";

    /// <summary>The page whose folder action opens this one; null for top-level pages.</summary>
    public Page? Parent { get; internal set; }

    /// <summary>The key on <see cref="Parent"/> that opens this folder.</summary>
    public KeyAction? Opener { get; internal set; }

    public IReadOnlyList<Page> Folders => folders;

    internal void AddFolder(Page child) => folders.Add(child);

    public IEnumerable<KeyAction> Actions(string controllerType = "Keypad")
    {
        if (Manifest["Controllers"] is not JsonArray controllers)
            yield break;

        foreach (var controller in controllers.OfType<JsonObject>())
        {
            if ((string?)controller["Type"] != controllerType || controller["Actions"] is not JsonObject actions)
                continue;

            foreach (var (slot, value) in actions)
            {
                if (value is JsonObject json && TryParseSlot(slot, out var column, out var row))
                    yield return new KeyAction(this, controllerType, column, row, json);
            }
        }
    }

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
