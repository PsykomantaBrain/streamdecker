using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using StreamDecker.Core.Model;

namespace StreamDecker.App.ViewModels;

public abstract partial class TreeNode : ObservableObject
{
    public abstract string Title { get; }
    public virtual string Detail => "";
    public ObservableCollection<TreeNode> Children { get; } = [];

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [ObservableProperty]
    public partial bool IsVisible { get; set; } = true;
}

public sealed class DeviceNode : TreeNode
{
    public DeviceNode(Device device)
    {
        Device = device;
        foreach (var profile in device.Profiles)
            Children.Add(new ProfileNode(device, profile));
        IsExpanded = true;
    }

    public Device Device { get; }
    public override string Title => Device.Name;
    public override string Detail => $"{Device.Columns}×{Device.Rows} · {Device.Profiles.Count} profiles";
}

public sealed class ProfileNode : TreeNode
{
    public ProfileNode(Device device, Profile profile)
    {
        Device = device;
        Profile = profile;
        Rebuild();
    }

    string structure = "";

    /// <summary>Recreates the page and folder nodes when an edit changed the profile's structure or folder names.</summary>
    public void Rebuild()
    {
        var current = string.Join('|', Profile.Pages.Concat(Profile.UnlinkedPages).Select(Describe));
        if (current == structure && Children.Count > 0)
            return;
        structure = current;

        Children.Clear();
        for (var i = 0; i < Profile.Pages.Count; i++)
            Children.Add(new PageNode(Device, Profile.Pages[i], $"Page {PageLabels.ForTopLevel(Profile.Pages[i], i)}"));
        foreach (var page in Profile.UnlinkedPages)
            Children.Add(new PageNode(Device, page, "Unlinked page"));
    }

    static string Describe(Page page) =>
        $"{page.Id}:{PageLabels.ForFolder(page)}[{string.Join(',', page.Folders.Select(Describe))}]";

    public Device Device { get; }
    public Profile Profile { get; }
    public override string Title => Profile.Name.Length > 0 ? Profile.Name : "(unnamed)";
}

public sealed class PageNode : TreeNode
{
    public PageNode(Device device, Page page, string title)
    {
        Device = device;
        Page = page;
        Title = title;
        foreach (var folder in page.Folders)
            Children.Add(new PageNode(device, folder, PageLabels.ForFolder(folder)));
    }

    public Device Device { get; }
    public Page Page { get; }
    public override string Title { get; }
    public bool IsFolder => Page.Parent is not null;
}
