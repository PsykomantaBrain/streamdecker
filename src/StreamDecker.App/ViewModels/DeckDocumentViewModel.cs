using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StreamDecker.Core.Model;

namespace StreamDecker.App.ViewModels;

public sealed record PageTab(Page Page, string Label, bool IsCurrent);

public sealed record Crumb(Page Page, string Label, bool IsLast);

/// <summary>An editor tab showing one profile on its device grid.</summary>
public partial class DeckDocumentViewModel : ObservableObject
{
    readonly EditorServices services;
    readonly HashSet<(int Column, int Row)> selection = [];
    (int Column, int Row)? anchor;

    public DeckDocumentViewModel(Device device, Profile profile, Page page, EditorServices services)
    {
        this.services = services;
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
    public partial bool IsInFolder { get; set; }

    public event Action? SelectionChanged;

    partial void OnCurrentPageChanged(Page value)
    {
        selection.Clear();
        anchor = null;
        Refresh();
    }

    public IReadOnlyCollection<(int Column, int Row)> SelectedSlots => selection;

    /// <summary>The selected slots that hold a key, in reading order.</summary>
    public IReadOnlyList<KeyAction> SelectedActions =>
        [.. Slots.Where(s => s.IsSelected && s.Action is not null).Select(s => s.Action!)];

    /// <summary>Where a paste lands: the top-left of the selection, or the first slot when nothing is selected.</summary>
    public (int Column, int Row) PasteAnchor =>
        selection.Count == 0 ? (0, 0) : (selection.Min(s => s.Column), selection.Min(s => s.Row));

    public KeySlotViewModel? SlotAt(int column, int row) =>
        column >= 0 && row >= 0 && column < Columns && row < Rows ? Slots[row * Columns + column] : null;

    public bool IsSelected(int column, int row) => selection.Contains((column, row));

    public void SelectOnly(int column, int row) => SetSelection([(column, row)], (column, row));

    public void Toggle(int column, int row)
    {
        var next = selection.ToHashSet();
        if (!next.Remove((column, row)))
            next.Add((column, row));
        SetSelection(next, (column, row));
    }

    /// <summary>Shift-click: selects the rectangle between the last clicked slot and this one.</summary>
    public void SelectRangeTo(int column, int row)
    {
        var from = anchor ?? (column, row);
        SelectRect(from.Column, from.Row, column, row, null, keepAnchor: true);
    }

    public void SelectRect(int column1, int row1, int column2, int row2, IEnumerable<(int Column, int Row)>? keep, bool keepAnchor = false)
    {
        var next = keep?.ToHashSet() ?? [];
        for (var row = Math.Max(0, Math.Min(row1, row2)); row <= Math.Min(Rows - 1, Math.Max(row1, row2)); row++)
        {
            for (var column = Math.Max(0, Math.Min(column1, column2)); column <= Math.Min(Columns - 1, Math.Max(column1, column2)); column++)
                next.Add((column, row));
        }
        SetSelection(next, keepAnchor ? anchor : (column1, row1));
    }

    public void SelectAll() => SelectRect(0, 0, Columns - 1, Rows - 1, null);

    public void ClearSelection() => SetSelection([], null);

    public void SetSelection(IEnumerable<(int Column, int Row)> slots, (int Column, int Row)? newAnchor)
    {
        var next = slots.Where(s => SlotAt(s.Column, s.Row) is not null).ToHashSet();
        anchor = newAnchor;
        if (next.SetEquals(selection))
            return;

        selection.Clear();
        selection.UnionWith(next);
        foreach (var slot in Slots)
            slot.IsSelected = selection.Contains((slot.Column, slot.Row));
        SelectionChanged?.Invoke();
    }

    /// <summary>Highlights where the selected keys would land. Returns false when they would leave the grid.</summary>
    public bool PreviewMove(int columnDelta, int rowDelta)
    {
        var targets = SelectedActions.Select(a => (Column: a.Column + columnDelta, Row: a.Row + rowDelta)).ToHashSet();
        var valid = (columnDelta != 0 || rowDelta != 0) && targets.All(t => SlotAt(t.Column, t.Row) is not null);
        foreach (var slot in Slots)
            slot.IsDropTarget = valid && targets.Contains((slot.Column, slot.Row));
        return valid;
    }

    public void ClearMovePreview()
    {
        foreach (var slot in Slots)
            slot.IsDropTarget = false;
    }

    public void MoveSelection(int columnDelta, int rowDelta)
    {
        ClearMovePreview();
        if (services.Session is not { } session)
            return;

        var moved = SelectedActions.Select(a => (a.Column, a.Row)).ToList();
        var page = CurrentPage;
        if (session.Move(page, moved, columnDelta, rowDelta, Columns, Rows) && CurrentPage == page)
            SetSelection(moved.Select(s => (s.Column + columnDelta, s.Row + rowDelta)), null);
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

    /// <summary>Rebuilds the grid from the model, keeping the selection. Returns false when the profile has no page left to show.</summary>
    public bool Refresh()
    {
        if (!Profile.Contains(CurrentPage))
        {
            var fallback = Profile.Pages.FirstOrDefault() ?? Profile.DefaultPage ?? Profile.AllPages.FirstOrDefault();
            if (fallback is null)
                return false;
            // Setting CurrentPage re-enters Refresh with a valid page.
            CurrentPage = fallback;
            return true;
        }

        var actions = new Dictionary<(int, int), KeyAction>();
        foreach (var action in CurrentPage.Actions())
            actions[(action.Column, action.Row)] = action;

        Slots.Clear();
        for (var row = 0; row < Rows; row++)
        {
            for (var column = 0; column < Columns; column++)
            {
                var action = actions.GetValueOrDefault((column, row));
                var image = services.Images.Get(action?.ImagePath, services.Session);
                Slots.Add(new KeySlotViewModel(column, row, action, image) { IsSelected = selection.Contains((column, row)) });
            }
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
        SelectionChanged?.Invoke();
        return true;
    }
}
