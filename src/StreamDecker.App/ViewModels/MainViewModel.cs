using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StreamDecker.App.Imaging;
using StreamDecker.Core.Devices;
using StreamDecker.Core.Model;

namespace StreamDecker.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    readonly KeyImageCache images = new();
    readonly string storePath;

    public MainViewModel(string? storePath = null)
    {
        this.storePath = storePath ?? ProfileStore.DefaultRootPath;
    }

    public ObservableCollection<DeviceNode> Devices { get; } = [];
    public ObservableCollection<DeckDocumentViewModel> Documents { get; } = [];
    public InspectorViewModel Inspector { get; } = new();

    /// <summary>Whatever the docking manager has focused: a document view model or a tool pane's content.</summary>
    [ObservableProperty]
    public partial object? ActiveContent { get; set; }

    [ObservableProperty]
    public partial DeckDocumentViewModel? ActiveDocument { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "";

    [ObservableProperty]
    public partial string FilterText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    partial void OnActiveContentChanged(object? value)
    {
        if (value is DeckDocumentViewModel document)
            ActiveDocument = document;
    }

    partial void OnActiveDocumentChanged(DeckDocumentViewModel? oldValue, DeckDocumentViewModel? newValue)
    {
        if (oldValue is not null)
            oldValue.PropertyChanged -= OnDocumentPropertyChanged;
        if (newValue is not null)
            newValue.PropertyChanged += OnDocumentPropertyChanged;
        Inspector.Key = newValue?.SelectedSlot?.Action;
    }

    void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DeckDocumentViewModel.SelectedSlot) && sender == ActiveDocument)
            Inspector.Key = ActiveDocument?.SelectedSlot?.Action;
    }

    partial void OnFilterTextChanged(string value)
    {
        var filter = value.Trim();
        foreach (var device in Devices)
        {
            foreach (var profile in device.Children)
                profile.IsVisible = filter.Length == 0 || profile.Title.Contains(filter, StringComparison.OrdinalIgnoreCase);
        }
    }

    [RelayCommand]
    public async Task ReloadAsync()
    {
        if (IsLoading)
            return;

        IsLoading = true;
        StatusText = "Loading profiles…";
        try
        {
            var store = await Task.Run(() => ProfileStore.Load(storePath, DeviceRegistry.ReadCurrentUser()));
            Apply(store);
        }
        finally
        {
            IsLoading = false;
        }
    }

    public DeckDocumentViewModel Open(Device device, Profile profile, Page? page = null)
    {
        var target = page ?? profile.Pages.FirstOrDefault() ?? profile.DefaultPage ?? profile.AllPages.FirstOrDefault();
        var document = Documents.FirstOrDefault(d => d.Profile == profile);

        if (document is null)
        {
            if (target is null)
                throw new InvalidOperationException($"Profile '{profile.Name}' has no pages.");
            document = new DeckDocumentViewModel(device, profile, target, images);
            Documents.Add(document);
        }
        else if (page is not null)
        {
            document.CurrentPage = page;
        }

        ActiveContent = document;
        return document;
    }

    public bool CanOpen(Profile profile) => profile.AllPages.Count > 0;

    void Apply(ProfileStore store)
    {
        var reopen = Documents.Select(d => (ProfileId: d.Profile.Id, PageId: d.CurrentPage.Id)).ToList();
        var activeId = ActiveDocument?.Profile.Id;

        images.Clear();
        Documents.Clear();
        ActiveDocument = null;
        Devices.Clear();
        foreach (var device in store.Devices)
            Devices.Add(new DeviceNode(device));
        OnFilterTextChanged(FilterText);

        foreach (var (profileId, pageId) in reopen)
        {
            foreach (var device in store.Devices)
            {
                if (device.Profiles.FirstOrDefault(p => p.Id == profileId) is { } profile && CanOpen(profile))
                    Open(device, profile, profile.FindPage(pageId));
            }
        }
        if (Documents.FirstOrDefault(d => d.Profile.Id == activeId) is { } active)
            ActiveContent = active;

        var profileCount = store.Profiles.Count();
        var pageCount = store.Profiles.Sum(p => p.AllPages.Count);
        StatusText = store.Errors.Count == 0
            ? $"{store.Devices.Count} devices · {profileCount} profiles · {pageCount} pages"
            : $"{store.Devices.Count} devices · {profileCount} profiles · {pageCount} pages · {store.Errors.Count} profiles could not be read";
    }
}
