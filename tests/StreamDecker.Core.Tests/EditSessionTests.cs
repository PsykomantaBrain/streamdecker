using System.IO.Compression;
using System.Text.Json.Nodes;
using StreamDecker.Core.Editing;
using StreamDecker.Core.IO;
using StreamDecker.Core.Model;

namespace StreamDecker.Core.Tests;

public sealed class EditSessionTests : IDisposable
{
    const string ProfileOne = "11111111-1111-1111-1111-111111111111";
    const string ProfileTwo = "22222222-2222-2222-2222-222222222222";
    const string PageA = "AAAAAAAA-0000-0000-0000-000000000001";
    const string PageB = "AAAAAAAA-0000-0000-0000-000000000002";
    const string Folder = "AAAAAAAA-0000-0000-0000-00000000000F";
    const string OtherPage = "BBBBBBBB-0000-0000-0000-000000000001";
    const int Columns = 8;
    const int Rows = 4;

    readonly string root = Path.Combine(Path.GetTempPath(), "streamdecker-edit-" + Guid.NewGuid().ToString("N"));
    readonly string storePath;
    readonly string backupPath;

    public EditSessionTests()
    {
        storePath = Path.Combine(root, "ProfilesV3");
        backupPath = Path.Combine(root, "Backups");

        var one = Path.Combine(storePath, ProfileOne + ".sdProfile");
        WriteProfile(one, "One", "dev-1", PageA, PageB);
        WritePage(one, PageA, new JsonObject
        {
            ["0,0"] = Key("text", "com.test.text", "Alpha", "Images/ALPHA.png", new JsonObject { ["value"] = 1 }),
            ["1,0"] = Key("folder", KeyAction.OpenFolderUuid, "Lights", null, new JsonObject { ["ProfileUUID"] = Folder }),
            ["2,0"] = Key("toggle", "com.test.toggle", "Off", null, new JsonObject(), linkedTitle: true, extraState: "On"),
        });
        WritePage(one, PageB, null);
        WritePage(one, Folder, new JsonObject
        {
            ["0,0"] = Key("back", KeyAction.BackToParentUuid, "", null, null),
            ["3,1"] = Key("inner", "com.test.text", "Inner", "Images/INNER.png", new JsonObject { ["value"] = 2 }),
        });
        File.WriteAllBytes(Path.Combine(one, "Profiles", PageA, "Images", "ALPHA.png"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(one, "Profiles", Folder, "Images", "INNER.png"), [4, 5, 6]);

        var two = Path.Combine(storePath, ProfileTwo + ".sdProfile");
        WriteProfile(two, "Two", "dev-2", OtherPage);
        WritePage(two, OtherPage, new JsonObject
        {
            ["5,2"] = Key("plain", "com.test.text", "Target", null, new JsonObject { ["value"] = 9 }),
        });
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void Move_into_empty_slot_and_undo()
    {
        var (session, page) = Open(PageA);

        Assert.True(session.Move(page, [(0, 0)], 3, 2, Columns, Rows));

        Assert.Null(page.ActionAt(0, 0));
        Assert.Equal("Alpha", page.ActionAt(3, 2)!.Title);

        session.Undo();
        Assert.Equal("Alpha", page.ActionAt(0, 0)!.Title);
        Assert.Null(page.ActionAt(3, 2));

        session.Redo();
        Assert.Equal("Alpha", page.ActionAt(3, 2)!.Title);
    }

    [Fact]
    public void Move_onto_an_occupied_slot_swaps()
    {
        var (session, page) = Open(PageA);

        Assert.True(session.Move(page, [(0, 0)], 2, 0, Columns, Rows));

        Assert.Equal("Off", page.ActionAt(0, 0)!.Title);
        Assert.Equal("Alpha", page.ActionAt(2, 0)!.Title);
        Assert.Equal("Lights", page.ActionAt(1, 0)!.Title);
    }

    [Fact]
    public void Overlapping_group_move_sends_the_displaced_key_to_the_vacated_end()
    {
        var (session, page) = Open(PageA);

        Assert.True(session.Move(page, [(0, 0), (1, 0)], 1, 0, Columns, Rows));

        Assert.Equal("Off", page.ActionAt(0, 0)!.Title);
        Assert.Equal("Alpha", page.ActionAt(1, 0)!.Title);
        Assert.Equal("Lights", page.ActionAt(2, 0)!.Title);
    }

    [Fact]
    public void Move_off_the_grid_is_refused()
    {
        var (session, page) = Open(PageA);

        Assert.False(session.Move(page, [(0, 0), (2, 0)], 6, 0, Columns, Rows));

        Assert.Equal("Alpha", page.ActionAt(0, 0)!.Title);
        Assert.False(session.CanUndo);
        Assert.Equal(0, session.PendingChangeCount);
    }

    [Fact]
    public void Paste_gives_each_copy_its_own_id_and_image()
    {
        var (session, page) = Open(PageA);
        var target = session.Store.Profiles.Single(p => p.Id == ProfileTwo).FindPage(OtherPage)!;
        var source = page.ActionAt(0, 0)!;

        var result = session.Paste(session.Copy([source]), target, 1, 1, Columns, Rows);

        Assert.Equal(new PasteResult(1, 0), result);
        var pasted = target.ActionAt(1, 1)!;
        Assert.Equal("Alpha", pasted.Title);
        Assert.NotEqual((string?)source.Json["ActionID"], (string?)pasted.Json["ActionID"]);
        Assert.NotEqual(source.ImagePath, pasted.ImagePath);
        Assert.StartsWith(target.FolderPath, pasted.ImagePath);
        Assert.EndsWith(".png", pasted.ImagePath);
        Assert.Equal(source.ImagePath, session.FindPendingImage(pasted.ImagePath!)!.SourcePath);

        ApplyService.Execute(session.BuildPlan(), backupPath);

        Assert.Equal([1, 2, 3], File.ReadAllBytes(pasted.ImagePath!));
        var reloaded = Profile.Load(target.Profile.FolderPath).FindPage(OtherPage)!;
        Assert.Equal("Alpha", reloaded.ActionAt(1, 1)!.Title);
        Assert.Equal("Target", reloaded.ActionAt(5, 2)!.Title);
    }

    [Fact]
    public void Paste_skips_keys_that_fall_outside_the_grid()
    {
        var (session, page) = Open(PageA);
        var payload = session.Copy([page.ActionAt(0, 0)!, page.ActionAt(2, 0)!]);

        var result = session.Paste(payload, page, 6, 3, Columns, Rows);

        Assert.Equal(new PasteResult(1, 1), result);
        Assert.Equal("Alpha", page.ActionAt(6, 3)!.Title);
    }

    [Fact]
    public void Pasting_a_folder_into_another_profile_copies_its_pages()
    {
        var (session, page) = Open(PageA);
        var otherProfile = session.Store.Profiles.Single(p => p.Id == ProfileTwo);
        var target = otherProfile.FindPage(OtherPage)!;

        session.Paste(session.Copy([page.ActionAt(1, 0)!]), target, 0, 0, Columns, Rows);

        var copy = Assert.Single(target.Folders);
        Assert.NotEqual(Folder, copy.Id);
        Assert.Equal(copy.Id, target.ActionAt(0, 0)!.FolderTargetId);
        Assert.Equal("Inner", copy.ActionAt(3, 1)!.Title);
        Assert.Null(copy.BaselineBytes);

        session.Undo();
        Assert.Empty(target.Folders);
        Assert.Equal(0, session.PendingChangeCount);

        session.Redo();
        var plan = session.BuildPlan();
        Assert.Equal(2, plan.Writes.Count);
        ApplyService.Execute(plan, backupPath);

        var reloaded = Profile.Load(otherProfile.FolderPath);
        var reloadedFolder = Assert.Single(reloaded.FindPage(OtherPage)!.Folders);
        Assert.Equal([4, 5, 6], File.ReadAllBytes(reloadedFolder.ActionAt(3, 1)!.ImagePath!));
        Assert.Empty(reloaded.UnlinkedPages);
    }

    [Fact]
    public void Deleting_a_folder_key_removes_its_page_on_apply_and_backs_it_up()
    {
        var (session, page) = Open(PageA);
        var folderPath = page.Folders.Single().FolderPath;

        session.Delete([page.ActionAt(1, 0)!]);
        var plan = session.BuildPlan();

        Assert.Equal(Folder, Assert.Single(plan.Deletes).Id);
        var backup = ApplyService.Execute(plan, backupPath);
        session.MarkApplied(plan);

        Assert.False(Directory.Exists(folderPath));
        Assert.False(session.CanUndo);
        Assert.Equal(0, session.PendingChangeCount);
        using var zip = ZipFile.OpenRead(backup);
        Assert.Contains(zip.Entries, e => e.FullName == $"{ProfileOne}.sdProfile/Profiles/{Folder}/Images/INNER.png");
    }

    [Fact]
    public void Paste_appearance_keeps_the_targets_title_and_state_count()
    {
        var (session, page) = Open(PageA);
        var payload = session.Copy([page.ActionAt(0, 0)!]);

        var result = session.PasteAppearance(payload, [page.ActionAt(2, 0)!, page.ActionAt(1, 0)!]);

        Assert.Equal(2, result.Placed);
        var toggle = page.ActionAt(2, 0)!;
        Assert.Equal(2, toggle.States!.Count);
        Assert.Equal("Off", (string?)toggle.States[0]!["Title"]);
        Assert.Equal("On", (string?)toggle.States[1]!["Title"]);
        Assert.Equal("#00ff00", (string?)toggle.States[1]!["TitleColor"]);
        Assert.NotNull(session.FindPendingImage(toggle.ImagePath!));
        Assert.NotEqual((string?)toggle.States[0]!["Image"], (string?)page.ActionAt(1, 0)!.States![0]!["Image"]);
    }

    [Fact]
    public void Paste_settings_only_applies_to_the_same_action_type()
    {
        var (session, page) = Open(PageA);
        var target = session.Store.Profiles.Single(p => p.Id == ProfileTwo).FindPage(OtherPage)!;
        var payload = session.Copy([page.ActionAt(0, 0)!]);

        var result = session.PasteSettings(payload, [target.ActionAt(5, 2)!, page.ActionAt(2, 0)!]);

        Assert.Equal(new PasteResult(1, 1), result);
        Assert.Equal(1, (int)target.ActionAt(5, 2)!.Settings!["value"]!);
        Assert.Equal("Target", target.ActionAt(5, 2)!.Title);
    }

    [Fact]
    public void Title_edits_follow_linked_titles_and_coalesce_into_one_undo_step()
    {
        var (session, page) = Open(PageA);

        session.SetStateProperty([page.ActionAt(2, 0)!], 0, "Title", "A");
        session.SetStateProperty([page.ActionAt(2, 0)!], 0, "Title", "AB");

        var toggle = page.ActionAt(2, 0)!;
        Assert.Equal("AB", (string?)toggle.States![0]!["Title"]);
        Assert.Equal("AB", (string?)toggle.States[1]!["Title"]);

        session.Undo();
        Assert.Equal("Off", page.ActionAt(2, 0)!.Title);
        Assert.False(session.CanUndo);
    }

    [Fact]
    public void Set_image_adds_a_pending_file_and_keeps_keys_sorted()
    {
        var (session, page) = Open(PageA);

        session.SetImage([page.ActionAt(2, 0)!], 0, PendingImage.FromBytes([7, 7]), ".png");

        var state = (JsonObject)page.ActionAt(2, 0)!.States![0]!;
        var names = state.Select(p => p.Key).ToList();
        Assert.Equal(names.Order(StringComparer.Ordinal), names);

        var plan = session.BuildPlan();
        var image = Assert.Single(plan.Images);
        ApplyService.Execute(plan, backupPath);
        Assert.Equal([7, 7], File.ReadAllBytes(image.Key));
    }

    [Fact]
    public void Undoing_everything_leaves_nothing_to_apply()
    {
        var (session, page) = Open(PageA);

        session.Delete([page.ActionAt(0, 0)!]);
        Assert.Equal(1, session.PendingChangeCount);
        session.Undo();

        Assert.Equal(0, session.PendingChangeCount);
        Assert.Equal(page.BaselineBytes, ManifestJson.Serialize(page.Manifest));
    }

    [Fact]
    public void Plan_reports_pages_changed_on_disk_since_load()
    {
        var (session, page) = Open(PageA);
        session.Delete([page.ActionAt(0, 0)!]);
        File.AppendAllText(page.ManifestPath, " ");

        Assert.Same(page, Assert.Single(session.BuildPlan().Conflicts));
    }

    (EditSession Session, Page Page) Open(string pageId)
    {
        var store = ProfileStore.Load(storePath);
        return (new EditSession(store), store.Profiles.Select(p => p.FindPage(pageId)).First(p => p is not null)!);
    }

    static JsonObject Key(string id, string uuid, string title, string? image, JsonObject? settings, bool linkedTitle = false, string? extraState = null)
    {
        JsonObject State(string stateTitle)
        {
            var state = new JsonObject { ["FontSize"] = 12 };
            if (image is not null)
                state["Image"] = image;
            state["Title"] = stateTitle;
            state["TitleColor"] = image is not null ? "#00ff00" : "#ffffff";
            return state;
        }

        var states = new JsonArray(State(title));
        if (extraState is not null)
            states.Add(State(extraState));

        return new JsonObject
        {
            ["ActionID"] = id,
            ["LinkedTitle"] = linkedTitle,
            ["Name"] = id,
            ["Settings"] = settings,
            ["State"] = 0,
            ["States"] = states,
            ["UUID"] = uuid,
        };
    }

    static void WriteProfile(string folder, string name, string deviceUuid, params string[] pages)
    {
        var manifest = new JsonObject
        {
            ["Device"] = new JsonObject { ["Model"] = "20GAT9901", ["UUID"] = deviceUuid },
            ["Name"] = name,
            ["Pages"] = new JsonObject
            {
                ["Current"] = pages[0].ToLowerInvariant(),
                ["Default"] = Guid.NewGuid().ToString(),
                ["Pages"] = new JsonArray([.. pages.Select(p => (JsonNode)p.ToLowerInvariant())]),
            },
            ["Version"] = "3.0",
        };
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "manifest.json"), ManifestJson.Serialize(manifest));
    }

    static void WritePage(string profileFolder, string id, JsonObject? actions)
    {
        var folder = Path.Combine(profileFolder, "Profiles", id);
        Directory.CreateDirectory(Path.Combine(folder, "Images"));
        var manifest = new JsonObject
        {
            ["Controllers"] = new JsonArray(new JsonObject { ["Actions"] = actions, ["Type"] = "Keypad" }),
            ["Icon"] = "",
            ["Name"] = "",
        };
        File.WriteAllBytes(Path.Combine(folder, "manifest.json"), ManifestJson.Serialize(manifest));
    }
}
