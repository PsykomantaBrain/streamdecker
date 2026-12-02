using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StreamDecker.App.Imaging;
using StreamDecker.Core.Model;

namespace StreamDecker.App.ViewModels;

public sealed record PageTab(Page Page, string Label, bool IsCurrent);

public sealed record Crumb(Page Page, string Label, bool IsLast);

/// <summary>An editor tab showing one profile on its device grid.</summary>
public partial class DeckDocumentViewModel : ObservableObject
{
    readonly KeyImageCache images;

    public DeckDocumentViewModel(Device device, Profile profile, Page page, KeyImageCache images)
    {
        this.images = images;
        Device = device;
        Profile = profile;
        CurrentPage = page;
    }

    public Device Device { get; }
    public Profile Profile { get; }

    public string Title => Profile.Name.Length > 0 ? Profile.Name : "(unnamed)";
    public string ToolTip => $"{Device.Name} — {Title}";
    public string ContentId => Profile.Id;
    public string DeviceName => Device.Name;
    public int Columns => Device.Columns;
    public int Rows => Device.Rows;

    public ObservableCollection<KeySlotViewModel> Slots { get; } = [];
    public ObservableCollection<PageTab> PageTabs { get; } = [];
    public ObservableCollection<Crumb> Breadcrumb { get; } = [];

    [ObservableProperty]
    public partial Page CurrentPage { get; set; }

    [ObservableProperty]
    public partial KeySlotViewModel? SelectedSlot { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBreadcrumb))]
    public partial bool IsInFolder { get; set; }

    public bool ShowBreadcrumb => IsInFolder;

    partial void OnCurrentPageChanged(Page value) => Rebuild();

    partial void OnSelectedSlotChanged(KeySlotViewModel? oldValue, KeySlotViewModel? newValue)
    {
        if (oldValue is not null)
            oldValue.IsSelected = false;
        if (newValue is not null)
            newValue.IsSelected = true;
    }

    [RelayCommand]
    void GoToPage(Page? page)
    {
        if (page is not null)
            CurrentPage = page;
    }

    /// <summary>Double-click behaviour: folder keys open their page, back keys return to the parent.</summary>
    public void Activate(KeySlotViewModel slot)
    {
        if (slot.IsFolder && slot.Action?.FolderTargetId is { } id && Profile.FindPage(id) is { } target)
            CurrentPage = target;
        else if (slot.IsBack && CurrentPage.Parent is { } parent)
            CurrentPage = parent;
    }

    void Rebuild()
    {
        SelectedSlot = null;

        var actions = new Dictionary<(int, int), KeyAction>();
        foreach (var action in CurrentPage.Actions())
            actions[(action.Column, action.Row)] = action;

        Slots.Clear();
        for (var row = 0; row < Rows; row++)
        {
            for (var column = 0; column < Columns; column++)
                Slots.Add(new KeySlotViewModel(column, row, actions.GetValueOrDefault((column, row)), images));
        }

        var chain = new List<Page>();
        for (var page = CurrentPage; page is not null && !chain.Contains(page); page = page.Parent)
            chain.Insert(0, page);
        var topLevel = chain[0];

        PageTabs.Clear();
        for (var i = 0; i < Profile.Pages.Count; i++)
        {
            var page = Profile.Pages[i];
            PageTabs.Add(new PageTab(page, PageLabels.ForTopLevel(page, i), page == topLevel));
        }

        Breadcrumb.Clear();
        for (var i = 0; i < chain.Count; i++)
        {
            var label = i == 0 ? PageLabels.ForTopLevel(chain[0], Profile) : PageLabels.ForFolder(chain[i]);
            Breadcrumb.Add(new Crumb(chain[i], label, i == chain.Count - 1));
        }

        IsInFolder = chain.Count > 1;
    }
}
