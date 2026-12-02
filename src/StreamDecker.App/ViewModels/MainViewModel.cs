using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using StreamDecker.Core.Devices;
using StreamDecker.Core.Editing;
using StreamDecker.Core.Host;
using StreamDecker.Core.IO;
using StreamDecker.Core.Model;

namespace StreamDecker.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    static readonly TimeSpan QuitTimeout = TimeSpan.FromSeconds(30);

    readonly EditorServices services = new();
    readonly string storePath;
    readonly IStreamDeckHost host;
    readonly string backupFolder;

    public MainViewModel(string? storePath = null, IStreamDeckHost? host = null, string? backupFolder = null)
    {
        this.storePath = storePath ?? ProfileStore.DefaultRootPath;
        this.host = host ?? new StreamDeckProcess();
        this.backupFolder = backupFolder ?? ApplyService.DefaultBackupFolder;
        Inspector = new InspectorViewModel(services);
    }

    public ObservableCollection<DeviceNode> Devices { get; } = [];
    public ObservableCollection<DeckDocumentViewModel> Documents { get; } = [];
    public InspectorViewModel Inspector { get; }

    /// <summary>Asks a yes/no question; set by the window.</summary>
    public Func<string, bool> Confirm { get; set; } = _ => true;

    public Action<string> ShowError { get; set; } = _ => { };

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
    [NotifyPropertyChangedFor(nameof(CanApply))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply), nameof(IsDirty), nameof(ApplyLabel))]
    public partial int PendingChanges { get; set; }

    public bool IsDirty => PendingChanges > 0;
    public bool CanApply => IsDirty && !IsBusy;
    public string ApplyLabel => IsDirty ? $"Apply to Stream Deck ({PendingChanges})" : "Apply to Stream Deck";

    EditSession? Session => services.Session;

    partial void OnActiveContentChanged(object? value)
    {
        if (value is DeckDocumentViewModel document)
            ActiveDocument = document;
    }

    partial void OnActiveDocumentChanged(DeckDocumentViewModel? oldValue, DeckDocumentViewModel? newValue)
    {
        if (oldValue is not null)
            oldValue.SelectionChanged -= UpdateInspector;
        if (newValue is not null)
            newValue.SelectionChanged += UpdateInspector;
        UpdateInspector();
    }

    void UpdateInspector() => Inspector.SetSelection(ActiveDocument?.SelectedActions ?? []);

    partial void OnFilterTextChanged(string value)
    {
        var filter = value.Trim();
        foreach (var device in Devices)
        {
            foreach (var profile in device.Children)
                profile.IsVisible = filter.Length == 0 || profile.Title.Contains(filter, StringComparison.OrdinalIgnoreCase);
        }
    }

    public async Task ReloadAsync()
    {
        if (IsBusy)
            return;
        if (IsDirty && !Confirm($"Reloading discards {PendingChanges} unapplied change(s). Reload anyway?"))
            return;

        IsBusy = true;
        StatusText = "Loading profiles…";
        try
        {
            var store = await Task.Run(() => ProfileStore.Load(storePath, DeviceRegistry.ReadCurrentUser()));
            SetStore(store);
        }
        finally
        {
            IsBusy = false;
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
            document = new DeckDocumentViewModel(device, profile, target, services);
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

    void SetStore(ProfileStore store)
    {
        var reopen = Documents.Select(d => (ProfileId: d.Profile.Id, PageId: d.CurrentPage.Id)).ToList();
        var activeId = ActiveDocument?.Profile.Id;

        if (services.Session is { } old)
            old.Changed -= OnSessionChanged;
        services.Session = new EditSession(store);
        services.Session.Changed += OnSessionChanged;
        services.Images.Clear();
        PendingChanges = 0;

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

    void OnSessionChanged(IReadOnlyCollection<Profile> profiles)
    {
        foreach (var document in Documents.Where(d => profiles.Contains(d.Profile)).ToList())
        {
            if (!document.Refresh())
                Documents.Remove(document);
        }

        foreach (var node in Devices.SelectMany(d => d.Children.OfType<ProfileNode>()).Where(n => profiles.Contains(n.Profile)))
            node.Rebuild();

        PendingChanges = Session?.PendingChangeCount ?? 0;
    }

    public bool CanUndo => Session?.CanUndo == true && !IsBusy;
    public bool CanRedo => Session?.CanRedo == true && !IsBusy;
    public bool HasSelectedKeys => ActiveDocument?.SelectedActions.Count > 0 && !IsBusy;
    public bool CanPaste => ActiveDocument is not null && services.Clipboard is { Items.Count: > 0 } && !IsBusy;
    public bool CanPasteOntoKeys => CanPaste && HasSelectedKeys;
    public bool HasDocument => ActiveDocument is not null;

    public void Undo()
    {
        if (Session?.UndoLabel is { } label)
        {
            Session.Undo();
            StatusText = $"Undid: {label}";
        }
    }

    public void Redo()
    {
        if (Session?.RedoLabel is { } label)
        {
            Session.Redo();
            StatusText = $"Redid: {label}";
        }
    }

    public void Copy()
    {
        if (ActiveDocument is not { } document || Session is not { } session)
            return;
        var keys = document.SelectedActions;
        if (keys.Count == 0)
            return;
        services.Clipboard = session.Copy(keys);
        StatusText = keys.Count == 1 ? "Copied 1 key" : $"Copied {keys.Count} keys";
    }

    public void Cut()
    {
        if (ActiveDocument is not { } document || Session is not { } session)
            return;
        var keys = document.SelectedActions;
        if (keys.Count == 0)
            return;
        services.Clipboard = session.Copy(keys);
        session.Delete(keys);
        StatusText = keys.Count == 1 ? "Cut 1 key" : $"Cut {keys.Count} keys";
    }

    public void Delete()
    {
        if (ActiveDocument is { } document && Session is { } session)
            session.Delete(document.SelectedActions);
    }

    public void Paste()
    {
        if (ActiveDocument is not { } document || Session is not { } session || services.Clipboard is not { } payload)
            return;

        var (column, row) = document.PasteAnchor;
        var page = document.CurrentPage;
        var result = session.Paste(payload, page, column, row, document.Columns, document.Rows);
        if (result.Placed > 0 && document.CurrentPage == page)
        {
            document.SetSelection(
                payload.Items.Select(i => (column + i.Column, row + i.Row)).Where(s => s.Item1 < document.Columns && s.Item2 < document.Rows),
                (column, row));
        }
        StatusText = Describe("Pasted", result, "outside the grid");
    }

    public void PasteAppearance()
    {
        if (ActiveDocument is { } document && Session is { } session && services.Clipboard is { } payload)
            StatusText = Describe("Restyled", session.PasteAppearance(payload, document.SelectedActions), "had nothing to match");
    }

    public void PasteSettings()
    {
        if (ActiveDocument is { } document && Session is { } session && services.Clipboard is { } payload)
            StatusText = Describe("Updated settings on", session.PasteSettings(payload, document.SelectedActions), "are a different action");
    }

    public void SelectAll() => ActiveDocument?.SelectAll();

    static string Describe(string verb, PasteResult result, string skippedReason)
    {
        var placed = result.Placed == 1 ? "1 key" : $"{result.Placed} keys";
        return result.Skipped == 0 ? $"{verb} {placed}" : $"{verb} {placed} · {result.Skipped} skipped ({skippedReason})";
    }

    public async Task ApplyAsync()
    {
        if (IsBusy || Session is not { } session)
            return;

        var plan = session.BuildPlan();
        if (plan.IsEmpty)
            return;

        if (plan.Conflicts.Count > 0)
        {
            var names = string.Join(", ", plan.Conflicts.Select(p => p.Profile.Name).Distinct().Take(5));
            if (!Confirm($"Stream Deck has changed {plan.Conflicts.Count} of the pages you edited since they were loaded ({names}).\n\n"
                         + "Applying overwrites its version of those pages. Apply anyway?"))
            {
                return;
            }
        }

        IsBusy = true;
        var wasRunning = false;
        try
        {
            wasRunning = await Task.Run(() => host.IsRunning);
            if (wasRunning)
            {
                StatusText = "Closing Stream Deck…";
                if (!await Task.Run(() => host.Quit(QuitTimeout)))
                {
                    ShowError("Stream Deck did not close, so nothing was written. Quit it from its tray icon and apply again.");
                    StatusText = "Apply cancelled";
                    return;
                }
            }

            StatusText = "Writing profiles…";
            var backup = await Task.Run(() => ApplyService.Execute(plan, backupFolder));
            session.MarkApplied(plan);

            var restarted = wasRunning && await Task.Run(host.Start);
            wasRunning = false;
            var pages = plan.Writes.Count == 1 ? "1 page" : $"{plan.Writes.Count} pages";
            StatusText = $"Applied {pages}{(restarted ? " · Stream Deck is restarting" : "")} · backup: {Path.GetFileName(backup)}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ShowError($"Applying failed part-way. The profiles as they were are in the newest backup in\n{backupFolder}\n\n{e.Message}");
            StatusText = "Apply failed";
        }
        finally
        {
            if (wasRunning)
                await Task.Run(host.Start);
            IsBusy = false;
            PendingChanges = session.PendingChangeCount;
        }
    }
}
