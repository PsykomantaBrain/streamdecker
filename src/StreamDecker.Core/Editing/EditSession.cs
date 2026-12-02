using System.Security.Cryptography;
using System.Text.Json.Nodes;
using StreamDecker.Core.IO;
using StreamDecker.Core.Model;

namespace StreamDecker.Core.Editing;

/// <summary>
/// All in-memory edits to a loaded <see cref="ProfileStore"/>: every change goes through here so it
/// can be undone and later written by <see cref="ApplyPlan"/>. Not thread-safe.
/// </summary>
public sealed class EditSession
{
    const string ImagePrefix = "Images/";
    static readonly TimeSpan CoalesceWindow = TimeSpan.FromSeconds(3);

    readonly Dictionary<string, PendingImage> pendingImages = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<Page> touched = [];
    readonly HashSet<Page> unlinkedAtLoad;
    readonly List<UndoEntry> undo = [];
    readonly List<UndoEntry> redo = [];
    Transaction? current;

    public EditSession(ProfileStore store)
    {
        Store = store;
        unlinkedAtLoad = [.. store.Profiles.SelectMany(p => p.UnlinkedPages)];
    }

    public ProfileStore Store { get; }

    /// <summary>Raised after every edit, undo, redo and apply, with the profiles whose pages changed.</summary>
    public event Action<IReadOnlyCollection<Profile>>? Changed;

    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;
    public string? UndoLabel => undo.Count > 0 ? undo[^1].Label : null;
    public string? RedoLabel => redo.Count > 0 ? redo[^1].Label : null;

    /// <summary>Where to read an image from when its manifest path has not been written yet.</summary>
    public PendingImage? FindPendingImage(string absolutePath) => pendingImages.GetValueOrDefault(absolutePath);

    public void Delete(IReadOnlyCollection<KeyAction> keys)
    {
        if (keys.Count == 0)
            return;
        Run(keys.Count == 1 ? "Delete key" : $"Delete {keys.Count} keys", null, () =>
        {
            foreach (var key in keys)
            {
                Touch(key.Page);
                key.Page.SetAction(key.Column, key.Row, null);
            }
        });
    }

    /// <summary>
    /// Moves the keys at <paramref name="slots"/> by a column/row offset. Keys in the way swap into the
    /// slots being vacated. Returns false, changing nothing, when any key would leave the grid.
    /// </summary>
    public bool Move(Page page, IReadOnlyCollection<(int Column, int Row)> slots, int columnDelta, int rowDelta, int columns, int rows)
    {
        var moving = slots.Where(s => page.ActionAt(s.Column, s.Row) is not null).ToHashSet();
        if (moving.Count == 0 || (columnDelta == 0 && rowDelta == 0))
            return false;

        var targets = moving.Select(s => (Column: s.Column + columnDelta, Row: s.Row + rowDelta)).ToHashSet();
        if (targets.Any(t => t.Column < 0 || t.Row < 0 || t.Column >= columns || t.Row >= rows))
            return false;

        Run(moving.Count == 1 ? "Move key" : $"Move {moving.Count} keys", null, () =>
        {
            Touch(page);
            var placed = new Dictionary<(int Column, int Row), JsonObject>();

            foreach (var source in moving)
                placed[(source.Column + columnDelta, source.Row + rowDelta)] = Detach(page, source);

            foreach (var target in targets.Where(t => !moving.Contains(t)))
            {
                if (page.ActionAt(target.Column, target.Row) is null)
                    continue;
                // Walk back along the move until reaching a slot nothing is moving into.
                var free = (Column: target.Column - columnDelta, Row: target.Row - rowDelta);
                while (targets.Contains(free))
                    free = (free.Column - columnDelta, free.Row - rowDelta);
                placed[free] = Detach(page, target);
            }

            foreach (var (slot, json) in placed)
                page.SetAction(slot.Column, slot.Row, json);
        });
        return true;
    }

    public ClipboardPayload Copy(IReadOnlyCollection<KeyAction> keys)
    {
        if (keys.Count == 0)
            return new ClipboardPayload([]);

        var left = keys.Min(k => k.Column);
        var top = keys.Min(k => k.Row);
        var items = keys
            .OrderBy(k => k.Row).ThenBy(k => k.Column)
            .Select(key => new ClipboardItem(
                key.Column - left,
                key.Row - top,
                (JsonObject)key.Json.DeepClone(),
                CaptureImages(key.Json, key.Page),
                CaptureFolder(key, [])))
            .ToList();
        return new ClipboardPayload(items);
    }

    /// <summary>Pastes whole keys with the payload's top-left at the anchor slot. Keys falling outside the grid are skipped.</summary>
    public PasteResult Paste(ClipboardPayload payload, Page target, int anchorColumn, int anchorRow, int columns, int rows)
    {
        var fitting = payload.Items
            .Where(i => anchorColumn + i.Column < columns && anchorRow + i.Row < rows)
            .ToList();
        if (fitting.Count == 0)
            return new PasteResult(0, payload.Items.Count);

        Run(fitting.Count == 1 ? "Paste key" : $"Paste {fitting.Count} keys", null, () =>
        {
            Touch(target);
            foreach (var item in fitting)
            {
                var json = (JsonObject)item.Json.DeepClone();
                json["ActionID"] = Guid.NewGuid().ToString();
                RemapImages(json, item.Images, target);
                if (item.Folder is not null && json["Settings"] is JsonObject settings)
                    settings["ProfileUUID"] = InstantiateFolder(item.Folder, target.Profile).Id;
                target.SetAction(anchorColumn + item.Column, anchorRow + item.Row, json);
            }
        });
        return new PasteResult(fitting.Count, payload.Items.Count - fitting.Count);
    }

    /// <summary>
    /// Applies copied images and title styling to existing keys, keeping each target's own title text
    /// and state count. One copied key styles every target; several are matched by position.
    /// </summary>
    public PasteResult PasteAppearance(ClipboardPayload payload, IReadOnlyCollection<KeyAction> targets)
    {
        var matches = Match(payload, targets)
            .Where(m => m.Source.Json["States"] is JsonArray { Count: > 0 } && m.Target.States is { Count: > 0 })
            .ToList();
        if (matches.Count == 0)
            return new PasteResult(0, targets.Count);

        Run("Paste appearance", null, () =>
        {
            foreach (var (source, target) in matches)
            {
                Touch(target.Page);
                var live = target.Page.ActionAt(target.Column, target.Row)!;
                var sourceStates = (JsonArray)source.Json["States"]!;
                var targetStates = live.States!;

                for (var i = 0; i < targetStates.Count; i++)
                {
                    var styled = (JsonObject)sourceStates[Math.Min(i, sourceStates.Count - 1)]!.DeepClone();
                    var title = (targetStates[i] as JsonObject)?["Title"]?.DeepClone();
                    styled.Remove("Title");
                    if (title is not null)
                        JsonEdit.SetSorted(styled, "Title", title);
                    RemapImages(styled, source.Images, target.Page);
                    targetStates[i] = styled;
                }
            }
        });
        return new PasteResult(matches.Count, targets.Count - matches.Count);
    }

    /// <summary>Copies action settings onto existing keys of the same action type.</summary>
    public PasteResult PasteSettings(ClipboardPayload payload, IReadOnlyCollection<KeyAction> targets)
    {
        var matches = Match(payload, targets)
            .Where(m => (string?)m.Source.Json["UUID"] == m.Target.Uuid)
            .ToList();
        if (matches.Count == 0)
            return new PasteResult(0, targets.Count);

        Run("Paste settings", null, () =>
        {
            foreach (var (source, target) in matches)
            {
                Touch(target.Page);
                var live = target.Page.ActionAt(target.Column, target.Row)!;
                live.Json["Settings"] = source.Json["Settings"]?.DeepClone();
            }
        });
        return new PasteResult(matches.Count, targets.Count - matches.Count);
    }

    /// <summary>
    /// Sets (or with null, removes) one property of a state on every key. Titles follow
    /// <c>LinkedTitle</c>: a linked key gets the title on all of its states.
    /// </summary>
    public void SetStateProperty(IReadOnlyCollection<KeyAction> keys, int stateIndex, string name, JsonNode? value)
    {
        var editable = keys.Where(k => k.States is { } s && stateIndex < s.Count).ToList();
        if (editable.Count == 0)
            return;

        var pageIds = string.Join(',', editable.Select(k => $"{k.Page.Id}:{k.Column},{k.Row}"));
        Run($"Change {name}", $"{name}|{stateIndex}|{pageIds}", () =>
        {
            foreach (var key in editable)
            {
                Touch(key.Page);
                var live = key.Page.ActionAt(key.Column, key.Row)!;
                var states = live.States!;
                var linked = name == "Title" && live.Json["LinkedTitle"] is JsonValue l && l.TryGetValue<bool>(out var isLinked) && isLinked;

                for (var i = 0; i < states.Count; i++)
                {
                    if ((i == stateIndex || linked) && states[i] is JsonObject state)
                    {
                        if (value is null)
                            state.Remove(name);
                        else
                            JsonEdit.SetSorted(state, name, value.DeepClone());
                    }
                }
            }
        });
    }

    /// <param name="extension">Including the dot, e.g. ".png".</param>
    public void SetImage(IReadOnlyCollection<KeyAction> keys, int stateIndex, PendingImage image, string extension)
    {
        var editable = keys.Where(k => k.States is { } s && stateIndex < s.Count && s[stateIndex] is JsonObject).ToList();
        if (editable.Count == 0)
            return;

        Run("Change image", null, () =>
        {
            foreach (var key in editable)
            {
                Touch(key.Page);
                var relative = ImagePrefix + NewImageName() + extension;
                pendingImages[AbsoluteImagePath(key.Page, relative)] = image;
                var state = (JsonObject)key.Page.ActionAt(key.Column, key.Row)!.States![stateIndex]!;
                JsonEdit.SetSorted(state, "Image", relative);
            }
        });
    }

    public void Undo()
    {
        if (undo.Count == 0)
            return;
        var entry = undo[^1];
        undo.RemoveAt(undo.Count - 1);
        redo.Add(entry);

        foreach (var (page, before, _) in entry.Pages)
            page.Manifest = (JsonObject)before.DeepClone();
        foreach (var page in entry.AddedPages)
            page.Profile.RemovePage(page);
        Finish(entry);
    }

    public void Redo()
    {
        if (redo.Count == 0)
            return;
        var entry = redo[^1];
        redo.RemoveAt(redo.Count - 1);
        undo.Add(entry);

        foreach (var page in entry.AddedPages)
            page.Profile.AddPage(page);
        foreach (var (page, _, after) in entry.Pages)
            page.Manifest = (JsonObject)after.DeepClone();
        Finish(entry);
    }

    void Finish(UndoEntry entry)
    {
        var profiles = entry.Pages.Select(p => p.Page.Profile).Concat(entry.AddedPages.Select(p => p.Profile)).ToHashSet();
        foreach (var profile in profiles)
            profile.RebuildLinks();
        Changed?.Invoke(profiles);
    }

    void Run(string label, string? coalesceKey, Action body)
    {
        if (current is not null)
            throw new InvalidOperationException("Edits cannot be nested.");

        var transaction = current = new Transaction();
        try
        {
            body();
        }
        catch
        {
            foreach (var (page, before) in transaction.Before)
                page.Manifest = before;
            foreach (var page in transaction.AddedPages)
                page.Profile.RemovePage(page);
            throw;
        }
        finally
        {
            current = null;
        }

        var pages = transaction.Before
            .Select(p => (p.Key, p.Value, (JsonObject)p.Key.Manifest.DeepClone()))
            .ToList();
        var now = DateTime.UtcNow;

        if (coalesceKey is not null
            && undo.Count > 0
            && undo[^1] is { } last
            && last.CoalesceKey == coalesceKey
            && now - last.At < CoalesceWindow
            && last.AddedPages.Count == 0
            && transaction.AddedPages.Count == 0)
        {
            var merged = last.Pages.Select(p => (p.Page, p.Before, pages.First(n => n.Key == p.Page).Item3)).ToList();
            undo[^1] = new UndoEntry(label, coalesceKey, now, merged, []);
        }
        else
        {
            undo.Add(new UndoEntry(label, coalesceKey, now, pages, transaction.AddedPages));
        }
        redo.Clear();

        foreach (var page in transaction.Before.Keys.Concat(transaction.AddedPages))
            touched.Add(page);
        Finish(undo[^1]);
    }

    void Touch(Page page)
    {
        if (current is null)
            throw new InvalidOperationException("Pages may only change inside an edit.");
        if (!current.Before.ContainsKey(page) && !current.AddedPages.Contains(page))
            current.Before[page] = (JsonObject)page.Manifest.DeepClone();
    }

    static JsonObject Detach(Page page, (int Column, int Row) slot)
    {
        var json = page.ActionAt(slot.Column, slot.Row)!.Json;
        page.SetAction(slot.Column, slot.Row, null);
        return json;
    }

    static IEnumerable<(ClipboardItem Source, KeyAction Target)> Match(ClipboardPayload payload, IReadOnlyCollection<KeyAction> targets)
    {
        if (payload.Items.Count == 0 || targets.Count == 0)
            yield break;

        if (payload.Items.Count == 1)
        {
            foreach (var target in targets)
                yield return (payload.Items[0], target);
            yield break;
        }

        var left = targets.Min(t => t.Column);
        var top = targets.Min(t => t.Row);
        foreach (var target in targets)
        {
            var source = payload.Items.FirstOrDefault(i => i.Column == target.Column - left && i.Row == target.Row - top);
            if (source is not null)
                yield return (source, target);
        }
    }

    Dictionary<string, PendingImage> CaptureImages(JsonNode node, Page page)
    {
        var images = new Dictionary<string, PendingImage>(StringComparer.Ordinal);
        foreach (var value in JsonEdit.Strings(node))
        {
            if (!value.StartsWith(ImagePrefix, StringComparison.Ordinal) || images.ContainsKey(value))
                continue;
            var path = AbsoluteImagePath(page, value);
            if (pendingImages.TryGetValue(path, out var pending))
                images[value] = pending;
            else if (File.Exists(path))
                images[value] = PendingImage.FromFile(path);
        }
        return images;
    }

    ClipboardPage? CaptureFolder(KeyAction key, HashSet<Page> visited)
    {
        if (key.FolderTargetId is not { } id || key.Page.Profile.FindPage(id) is not { } page || !visited.Add(page))
            return null;

        var children = new Dictionary<string, ClipboardPage>(StringComparer.OrdinalIgnoreCase);
        foreach (var child in page.Actions())
        {
            if (child.FolderTargetId is { } childId && CaptureFolder(child, visited) is { } captured)
                children[childId] = captured;
        }
        return new ClipboardPage((JsonObject)page.Manifest.DeepClone(), CaptureImages(page.Manifest, page), children);
    }

    Page InstantiateFolder(ClipboardPage source, Profile profile)
    {
        var id = Guid.NewGuid().ToString().ToUpperInvariant();
        var page = new Page(profile, id, Path.Combine(profile.PagesPath, id), (JsonObject)source.Manifest.DeepClone(), null);
        profile.AddPage(page);
        current!.AddedPages.Add(page);

        RemapImages(page.Manifest, source.Images, page);
        foreach (var key in page.Actions().ToList())
        {
            key.Json["ActionID"] = Guid.NewGuid().ToString();
            if (key.FolderTargetId is { } childId
                && source.Children.TryGetValue(childId, out var child)
                && key.Settings is JsonObject settings)
            {
                settings["ProfileUUID"] = InstantiateFolder(child, profile).Id;
            }
        }
        return page;
    }

    void RemapImages(JsonNode node, IReadOnlyDictionary<string, PendingImage> sources, Page target)
    {
        var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
        JsonEdit.RewriteStrings(node, value =>
        {
            if (!sources.TryGetValue(value, out var source))
                return value;
            if (!renamed.TryGetValue(value, out var relative))
            {
                relative = ImagePrefix + NewImageName() + Path.GetExtension(value);
                renamed[value] = relative;
                pendingImages[AbsoluteImagePath(target, relative)] = source;
            }
            return relative;
        });
    }

    static string AbsoluteImagePath(Page page, string relative) =>
        Path.GetFullPath(Path.Combine(page.FolderPath, relative));

    // Same shape as the names the Stream Deck app generates: 26 base-32 characters and a trailing Z.
    static string NewImageName()
    {
        const string alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUV";
        Span<char> name = stackalloc char[27];
        for (var i = 0; i < 26; i++)
            name[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        name[26] = 'Z';
        return new string(name);
    }

    /// <summary>Pages whose content differs from disk, plus folders this session's edits orphaned.</summary>
    public int PendingChangeCount => BuildPlan(checkConflicts: false).ChangeCount;

    public ApplyPlan BuildPlan(bool checkConflicts = true)
    {
        var writes = new List<PageWrite>();
        var deletes = new List<Page>();
        var conflicts = new List<Page>();
        var images = new Dictionary<string, PendingImage>(StringComparer.OrdinalIgnoreCase);

        foreach (var page in touched)
        {
            if (!page.Profile.Contains(page))
                continue;

            var orphaned = page.Profile.UnlinkedPages.Contains(page) && !unlinkedAtLoad.Contains(page);
            if (orphaned)
            {
                if (page.BaselineBytes is not null)
                    deletes.Add(page);
                continue;
            }

            var bytes = ManifestJson.Serialize(page.Manifest);
            if (page.BaselineBytes is not null && bytes.AsSpan().SequenceEqual(page.BaselineBytes))
                continue;

            writes.Add(new PageWrite(page, bytes));
            foreach (var value in JsonEdit.Strings(page.Manifest))
            {
                if (value.StartsWith(ImagePrefix, StringComparison.Ordinal)
                    && AbsoluteImagePath(page, value) is var path
                    && pendingImages.TryGetValue(path, out var pending))
                {
                    images[path] = pending;
                }
            }

            if (checkConflicts && page.BaselineBytes is not null && !DiskMatchesBaseline(page))
                conflicts.Add(page);
        }

        // Folders orphaned by an edit to their parent were never touched themselves.
        foreach (var profile in touched.Select(p => p.Profile).Distinct())
        {
            foreach (var page in profile.UnlinkedPages)
            {
                if (!unlinkedAtLoad.Contains(page) && page.BaselineBytes is not null && !deletes.Contains(page))
                    deletes.Add(page);
            }
        }

        return new ApplyPlan(writes, images, deletes, conflicts);
    }

    static bool DiskMatchesBaseline(Page page)
    {
        try
        {
            return File.ReadAllBytes(page.ManifestPath).AsSpan().SequenceEqual(page.BaselineBytes);
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Records that a plan has been written to disk.</summary>
    public void MarkApplied(ApplyPlan plan)
    {
        foreach (var write in plan.Writes)
            write.Page.BaselineBytes = write.Bytes;
        foreach (var path in plan.Images.Keys)
            pendingImages.Remove(path);

        if (plan.Deletes.Count > 0)
        {
            foreach (var page in plan.Deletes)
            {
                page.Profile.RemovePage(page);
                touched.Remove(page);
            }
            // Undoing past this point would bring back keys that open folders no longer on disk.
            undo.Clear();
            redo.Clear();
        }

        var profiles = plan.Profiles;
        foreach (var profile in profiles)
            profile.RebuildLinks();
        Changed?.Invoke(profiles);
    }

    sealed class Transaction
    {
        public Dictionary<Page, JsonObject> Before { get; } = [];
        public List<Page> AddedPages { get; } = [];
    }

    sealed record UndoEntry(
        string Label,
        string? CoalesceKey,
        DateTime At,
        List<(Page Page, JsonObject Before, JsonObject After)> Pages,
        List<Page> AddedPages);
}
