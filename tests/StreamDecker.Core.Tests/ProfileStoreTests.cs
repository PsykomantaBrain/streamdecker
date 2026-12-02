using StreamDecker.Core.Model;

namespace StreamDecker.Core.Tests;

public sealed class ProfileStoreTests : IDisposable
{
    const string ProfileId = "11111111-1111-1111-1111-111111111111";
    const string PageA = "AAAAAAAA-0000-0000-0000-000000000001";
    const string PageB = "AAAAAAAA-0000-0000-0000-000000000002";
    const string DefaultPage = "AAAAAAAA-0000-0000-0000-00000000000D";
    const string FolderPage = "AAAAAAAA-0000-0000-0000-00000000000F";
    const string StrayPage = "AAAAAAAA-0000-0000-0000-00000000000E";

    readonly string root = Path.Combine(Path.GetTempPath(), "streamdecker-tests-" + Guid.NewGuid().ToString("N"));

    public ProfileStoreTests()
    {
        var profile = Path.Combine(root, ProfileId + ".sdProfile");
        Write(Path.Combine(profile, "manifest.json"),
            $$"""{"Device":{"Model":"20GAT9901","UUID":"@(1)[1/2/X]"},"Name":"Test","Pages":{"Current":"{{PageA.ToLowerInvariant()}}","Default":"{{DefaultPage.ToLowerInvariant()}}","Pages":["{{PageB.ToLowerInvariant()}}","{{PageA.ToLowerInvariant()}}"]},"Version":"3.0"}""");

        WritePage(profile, PageA,
            $$$"""{"1,0":{"ActionID":"a","Name":"Create Folder","Settings":{"ProfileUUID":"{{{FolderPage}}}"},"State":0,"States":[{"Image":"Images/X.png","Title":"INT\nLIGHTS","FontSize":12,"TitleAlignment":"middle","ShowTitle":true}],"UUID":"com.elgato.streamdeck.profile.openchild"},"7,3":{"ActionID":"b","Name":"Text","Settings":{},"State":1,"States":[{"Title":"off"},{"Title":"on","FontSize":"17"}],"UUID":"com.elgato.streamdeck.system.text"}}""");
        WritePage(profile, PageB, "null");
        WritePage(profile, DefaultPage, "null");
        WritePage(profile, FolderPage,
            """{"0,0":{"ActionID":"c","Name":"Back","Settings":null,"State":0,"States":[{}],"UUID":"com.elgato.streamdeck.profile.backtoparent"}}""");
        WritePage(profile, StrayPage, "{}");
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void Loads_pages_in_listed_order_and_links_folders()
    {
        var store = ProfileStore.Load(root);

        Assert.Empty(store.Errors);
        var device = Assert.Single(store.Devices);
        Assert.Equal("Stream Deck XL", device.Name);
        Assert.Equal((8, 4), (device.Columns, device.Rows));

        var profile = Assert.Single(device.Profiles);
        Assert.Equal("Test", profile.Name);
        Assert.Equal([PageB, PageA], profile.Pages.Select(p => p.Id));
        Assert.Equal(DefaultPage, profile.DefaultPage?.Id);
        Assert.Equal([StrayPage], profile.UnlinkedPages.Select(p => p.Id));

        var pageA = profile.Pages[1];
        var folder = Assert.Single(pageA.Folders);
        Assert.Equal(FolderPage, folder.Id);
        Assert.Same(pageA, folder.Parent);
        Assert.Equal((1, 0), (folder.Opener!.Column, folder.Opener.Row));
    }

    [Fact]
    public void Key_exposes_current_state_appearance()
    {
        var page = ProfileStore.Load(root).Profiles.Single().FindPage(PageA)!;
        var keys = page.Actions().ToDictionary(k => (k.Column, k.Row));

        var folderKey = keys[(1, 0)];
        Assert.Equal("INT\nLIGHTS", folderKey.Title);
        Assert.Equal(12, folderKey.FontSize);
        Assert.Equal(Path.Combine(page.FolderPath, "Images", "X.png"), folderKey.ImagePath);

        var toggled = keys[(7, 3)];
        Assert.Equal("on", toggled.Title);
        Assert.Equal(17, toggled.FontSize);
        Assert.Null(toggled.ImagePath);
        Assert.True(toggled.ShowTitle);
    }

    [Fact]
    public void Unreadable_profile_is_reported_without_failing_the_store()
    {
        Write(Path.Combine(root, "22222222-2222-2222-2222-222222222222.sdProfile", "manifest.json"), "{ not json");

        var store = ProfileStore.Load(root);

        Assert.Single(store.Errors);
        Assert.Single(store.Profiles);
    }

    static void WritePage(string profile, string id, string actionsJson) =>
        Write(Path.Combine(profile, "Profiles", id, "manifest.json"),
            $$"""{"Controllers":[{"Actions":{{actionsJson}},"Type":"Keypad"}],"Icon":"","Name":""}""");

    static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
