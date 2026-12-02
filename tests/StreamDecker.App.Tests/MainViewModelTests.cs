using System.IO;
using System.Text.Json.Nodes;
using StreamDecker.App.ViewModels;
using StreamDecker.Core.Host;
using StreamDecker.Core.IO;
using StreamDecker.Core.Model;

namespace StreamDecker.App.Tests;

public sealed class MainViewModelTests : IDisposable
{
    const string ProfileId = "11111111-1111-1111-1111-111111111111";
    const string PageId = "AAAAAAAA-0000-0000-0000-000000000001";

    readonly string root = Path.Combine(Path.GetTempPath(), "streamdecker-app-" + Guid.NewGuid().ToString("N"));
    readonly string storePath;
    readonly string backupPath;
    readonly FakeHost host = new();
    readonly List<string> errors = [];

    public MainViewModelTests()
    {
        storePath = Path.Combine(root, "ProfilesV3");
        backupPath = Path.Combine(root, "Backups");

        var profile = Path.Combine(storePath, ProfileId + ".sdProfile");
        Directory.CreateDirectory(profile);
        File.WriteAllBytes(Path.Combine(profile, "manifest.json"), ManifestJson.Serialize(new JsonObject
        {
            ["Device"] = new JsonObject { ["Model"] = "20GAT9901", ["UUID"] = "test-device" },
            ["Name"] = "Test",
            ["Pages"] = new JsonObject
            {
                ["Current"] = PageId.ToLowerInvariant(),
                ["Default"] = Guid.NewGuid().ToString(),
                ["Pages"] = new JsonArray(PageId.ToLowerInvariant()),
            },
            ["Version"] = "3.0",
        }));

        var page = Path.Combine(profile, "Profiles", PageId);
        Directory.CreateDirectory(Path.Combine(page, "Images"));
        File.WriteAllBytes(Path.Combine(page, "manifest.json"), ManifestJson.Serialize(new JsonObject
        {
            ["Controllers"] = new JsonArray(new JsonObject
            {
                ["Actions"] = new JsonObject { ["0,0"] = Key("One", 12), ["1,0"] = Key("Two", 9) },
                ["Type"] = "Keypad",
            }),
            ["Icon"] = "",
            ["Name"] = "",
        }));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public async Task Copy_paste_and_undo_track_pending_changes_and_selection()
    {
        var (main, document) = await OpenAsync();

        document.SelectOnly(0, 0);
        main.Copy();
        document.SelectOnly(4, 2);
        main.Paste();

        Assert.Equal("One", document.SlotAt(4, 2)!.Title);
        Assert.True(document.SlotAt(4, 2)!.IsSelected);
        Assert.Equal(1, main.PendingChanges);
        Assert.Equal("One", main.Inspector.Title);

        main.Undo();

        Assert.False(document.SlotAt(4, 2)!.HasAction);
        Assert.Equal(0, main.PendingChanges);
        Assert.False(main.CanUndo);
        Assert.True(main.CanRedo);
    }

    [Fact]
    public async Task Inspector_shows_shared_values_and_edits_every_selected_key()
    {
        var (main, document) = await OpenAsync();

        document.SelectRect(0, 0, 1, 0, null);

        Assert.Equal("2 keys selected", main.Inspector.Heading);
        Assert.True(main.Inspector.TitleIsMixed);
        Assert.Equal("", main.Inspector.FontSize);
        Assert.Equal("middle", main.Inspector.Alignment);

        main.Inspector.FontSize = "16";
        main.Inspector.TitleColor = "#FF0000";
        main.Inspector.Bold = true;

        Assert.Equal("16", main.Inspector.FontSize);
        foreach (var key in document.SelectedActions)
        {
            Assert.Equal(16, key.FontSize);
            Assert.Equal("#ff0000", key.TitleColor);
            Assert.Equal("Bold", key.FontStyle);
        }
        Assert.Equal(["One", "Two"], document.SelectedActions.Select(k => k.Title));
        Assert.Equal(1, main.PendingChanges);
    }

    [Fact]
    public async Task Dragging_a_selection_moves_the_keys_and_the_selection()
    {
        var (main, document) = await OpenAsync();
        document.SelectRect(0, 0, 1, 0, null);

        Assert.True(document.PreviewMove(2, 1));
        Assert.True(document.SlotAt(3, 1)!.IsDropTarget);
        Assert.False(document.PreviewMove(7, 0));
        document.MoveSelection(2, 1);

        Assert.Equal("One", document.SlotAt(2, 1)!.Title);
        Assert.Equal("Two", document.SlotAt(3, 1)!.Title);
        Assert.False(document.SlotAt(0, 0)!.HasAction);
        Assert.Equal([(2, 1), (3, 1)], document.SelectedSlots.Order());
        Assert.False(document.SlotAt(3, 1)!.IsDropTarget);
        Assert.Equal(1, main.PendingChanges);
    }

    [Fact]
    public async Task Apply_closes_stream_deck_writes_then_restarts_it()
    {
        var (main, document) = await OpenAsync();
        host.IsRunning = true;
        document.SelectOnly(0, 0);
        main.Inspector.Title = "Changed";

        await main.ApplyAsync();

        Assert.Equal(["quit", "start"], host.Calls);
        Assert.Empty(errors);
        Assert.Equal(0, main.PendingChanges);
        var onDisk = Profile.Load(Path.Combine(storePath, ProfileId + ".sdProfile")).FindPage(PageId)!;
        Assert.Equal("Changed", onDisk.ActionAt(0, 0)!.Title);
        Assert.Equal("Two", onDisk.ActionAt(1, 0)!.Title);
        Assert.Single(Directory.GetFiles(backupPath, "apply-*.zip"));
    }

    [Fact]
    public async Task Apply_writes_nothing_when_stream_deck_will_not_close()
    {
        var (main, document) = await OpenAsync();
        host.IsRunning = true;
        host.RefusesToQuit = true;
        var before = File.ReadAllBytes(document.CurrentPage.ManifestPath);
        document.SelectOnly(0, 0);
        main.Delete();

        await main.ApplyAsync();

        Assert.Single(errors);
        Assert.Equal(1, main.PendingChanges);
        Assert.Equal(before, File.ReadAllBytes(document.CurrentPage.ManifestPath));
        Assert.False(Directory.Exists(backupPath));
    }

    [Fact]
    public async Task Apply_leaves_stream_deck_closed_when_it_was_not_running()
    {
        var (main, document) = await OpenAsync();
        document.SelectOnly(1, 0);
        main.Delete();

        await main.ApplyAsync();

        Assert.Empty(host.Calls);
        Assert.Equal(0, main.PendingChanges);
    }

    async Task<(MainViewModel Main, DeckDocumentViewModel Document)> OpenAsync()
    {
        var main = new MainViewModel(storePath, host, backupPath) { ShowError = errors.Add };
        await main.ReloadAsync();
        var node = main.Devices.Single().Children.OfType<ProfileNode>().Single();
        return (main, main.Open(node.Device, node.Profile));
    }

    static JsonObject Key(string title, int fontSize) => new()
    {
        ["ActionID"] = Guid.NewGuid().ToString(),
        ["LinkedTitle"] = false,
        ["Name"] = "Text",
        ["Settings"] = new JsonObject(),
        ["State"] = 0,
        ["States"] = new JsonArray(new JsonObject
        {
            ["FontSize"] = fontSize,
            ["FontStyle"] = "",
            ["Title"] = title,
            ["TitleAlignment"] = "middle",
            ["TitleColor"] = "#ffffff",
        }),
        ["UUID"] = "com.test.text",
    };

    sealed class FakeHost : IStreamDeckHost
    {
        public List<string> Calls { get; } = [];
        public bool IsRunning { get; set; }
        public bool RefusesToQuit { get; set; }

        public bool Quit(TimeSpan timeout)
        {
            Calls.Add("quit");
            if (!RefusesToQuit)
                IsRunning = false;
            return !IsRunning;
        }

        public bool Start()
        {
            Calls.Add("start");
            IsRunning = true;
            return true;
        }
    }
}
