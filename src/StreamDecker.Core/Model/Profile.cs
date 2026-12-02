using System.Text.Json.Nodes;
using StreamDecker.Core.IO;

namespace StreamDecker.Core.Model;

/// <summary>One <c>&lt;ID&gt;.sdProfile</c> directory with all of its pages and folders.</summary>
public sealed class Profile
{
    public const string FolderExtension = ".sdProfile";

    readonly Dictionary<string, Page> allPages = new(StringComparer.OrdinalIgnoreCase);
    readonly List<Page> pages = [];
    readonly List<Page> unlinkedPages = [];

    Profile(string id, string folderPath, JsonObject manifest)
    {
        Id = id;
        FolderPath = folderPath;
        Manifest = manifest;
    }

    /// <summary>Upper-case GUID, as used for the directory name.</summary>
    public string Id { get; }

    public string FolderPath { get; }
    public string ManifestPath => Path.Combine(FolderPath, "manifest.json");
    public string PagesPath => Path.Combine(FolderPath, "Profiles");
    public JsonObject Manifest { get; }

    public string Name => Text(Manifest["Name"]);
    public string DeviceModel => Text((Manifest["Device"] as JsonObject)?["Model"]);
    public string DeviceUuid => Text((Manifest["Device"] as JsonObject)?["UUID"]);

    /// <summary>Top-level pages in display order.</summary>
    public IReadOnlyList<Page> Pages => pages;

    /// <summary>The hidden page listed as <c>Pages.Default</c>; never part of <see cref="Pages"/>.</summary>
    public Page? DefaultPage { get; private set; }

    /// <summary>Pages that are neither listed nor reachable through a folder action.</summary>
    public IReadOnlyList<Page> UnlinkedPages => unlinkedPages;

    public IReadOnlyCollection<Page> AllPages => allPages.Values;

    public Page? FindPage(string id) => allPages.GetValueOrDefault(id);

    public bool Contains(Page page) => allPages.GetValueOrDefault(page.Id) == page;

    public static Profile Load(string folderPath)
    {
        var manifestPath = Path.Combine(folderPath, "manifest.json");
        if (ManifestJson.Load(manifestPath) is not JsonObject manifest)
            throw new InvalidDataException($"Profile manifest is not a JSON object: {manifestPath}");

        var id = Path.GetFileNameWithoutExtension(folderPath);
        var profile = new Profile(id, folderPath, manifest);
        profile.LoadPages();
        profile.RebuildLinks();
        return profile;
    }

    internal void AddPage(Page page) => allPages[page.Id] = page;

    internal void RemovePage(Page page)
    {
        if (Contains(page))
            allPages.Remove(page.Id);
    }

    void LoadPages()
    {
        if (!Directory.Exists(PagesPath))
            return;

        foreach (var pageFolder in Directory.EnumerateDirectories(PagesPath))
        {
            var manifestPath = Path.Combine(pageFolder, "manifest.json");
            if (!File.Exists(manifestPath))
                continue;

            var bytes = File.ReadAllBytes(manifestPath);
            if (ManifestJson.Parse(bytes) is JsonObject pageManifest)
            {
                var id = Path.GetFileName(pageFolder);
                allPages[id] = new Page(this, id, pageFolder, pageManifest, bytes);
            }
        }
    }

    /// <summary>Recomputes page order, folder parents and unlinked pages from the manifests.</summary>
    internal void RebuildLinks()
    {
        pages.Clear();
        unlinkedPages.Clear();
        foreach (var page in allPages.Values)
            page.ClearLinks();

        var listed = Manifest["Pages"] as JsonObject;
        var linked = new HashSet<Page>();

        if (listed?["Pages"] is JsonArray order)
        {
            foreach (var entry in order)
            {
                if (FindPage(Text(entry)) is { } page && linked.Add(page))
                    pages.Add(page);
            }
        }

        DefaultPage = FindPage(Text(listed?["Default"]));
        if (DefaultPage is not null)
            linked.Add(DefaultPage);

        // Breadth-first from the listed pages, so a folder is claimed by the page nearest the top level.
        var queue = new Queue<Page>(linked);
        while (queue.Count > 0)
        {
            var page = queue.Dequeue();
            foreach (var key in page.Actions())
            {
                if (key.FolderTargetId is { } targetId && FindPage(targetId) is { } child && linked.Add(child))
                {
                    child.Parent = page;
                    child.Opener = key;
                    page.AddFolder(child);
                    queue.Enqueue(child);
                }
            }
        }

        unlinkedPages.AddRange(allPages.Values.Where(p => !linked.Contains(p)).OrderBy(p => p.Id, StringComparer.Ordinal));
    }

    static string Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
}
