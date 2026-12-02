using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using StreamDecker.App.ViewModels;

namespace StreamDecker.App.Views;

public partial class DeckDocumentView : UserControl
{
    // Key frame plus margins, in Surface units; matches the slot template.
    const double CellSize = 84;
    const double DragThreshold = 6;

    enum DragMode
    {
        None,
        PendingMove,
        Move,
        PendingMarquee,
        Marquee,
    }

    DragMode mode;
    Point dragStart;
    (int Column, int Row) startSlot;
    (int Column, int Row) moveDelta;
    bool startSlotWasSelected;
    List<(int Column, int Row)> marqueeKeep = [];

    public DeckDocumentView()
    {
        InitializeComponent();
    }

    DeckDocumentViewModel? Document => DataContext as DeckDocumentViewModel;

    (int Column, int Row) SlotAt(Point point, DeckDocumentViewModel document) =>
        (Math.Clamp((int)(point.X / CellSize), 0, document.Columns - 1),
         Math.Clamp((int)(point.Y / CellSize), 0, document.Rows - 1));

    void OnBackgroundMouseDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        Document?.ClearSelection();
    }

    void OnSurfaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Document is not { } document)
            return;

        Focus();
        e.Handled = true;
        dragStart = e.GetPosition(Surface);
        startSlot = SlotAt(dragStart, document);
        var slot = document.SlotAt(startSlot.Column, startSlot.Row);
        if (slot is null)
            return;

        if (e.ClickCount == 2)
        {
            document.Activate(slot);
            return;
        }

        startSlotWasSelected = slot.IsSelected;
        var modifiers = Keyboard.Modifiers;
        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            document.SelectRangeTo(startSlot.Column, startSlot.Row);
            return;
        }

        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            document.Toggle(startSlot.Column, startSlot.Row);
            marqueeKeep = [.. document.SelectedSlots];
            mode = DragMode.PendingMarquee;
        }
        else if (slot.HasAction)
        {
            if (!slot.IsSelected)
                document.SelectOnly(startSlot.Column, startSlot.Row);
            mode = DragMode.PendingMove;
        }
        else
        {
            document.SelectOnly(startSlot.Column, startSlot.Row);
            marqueeKeep = [];
            mode = DragMode.PendingMarquee;
        }

        Surface.CaptureMouse();
    }

    void OnSurfaceMouseMove(object sender, MouseEventArgs e)
    {
        if (mode == DragMode.None || Document is not { } document)
            return;

        var position = e.GetPosition(Surface);
        if (mode is DragMode.PendingMove or DragMode.PendingMarquee)
        {
            if ((position - dragStart).Length < DragThreshold)
                return;
            mode = mode == DragMode.PendingMove ? DragMode.Move : DragMode.Marquee;
        }

        var current = SlotAt(position, document);
        if (mode == DragMode.Move)
        {
            moveDelta = (current.Column - startSlot.Column, current.Row - startSlot.Row);
            Cursor = document.PreviewMove(moveDelta.Column, moveDelta.Row) || moveDelta == (0, 0) ? Cursors.SizeAll : Cursors.No;
        }
        else
        {
            var left = Math.Min(dragStart.X, position.X);
            var top = Math.Min(dragStart.Y, position.Y);
            Canvas.SetLeft(Marquee, left);
            Canvas.SetTop(Marquee, top);
            Marquee.Width = Math.Abs(position.X - dragStart.X);
            Marquee.Height = Math.Abs(position.Y - dragStart.Y);
            Marquee.Visibility = Visibility.Visible;
            document.SelectRect(startSlot.Column, startSlot.Row, current.Column, current.Row, marqueeKeep);
        }
    }

    void OnSurfaceMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (mode == DragMode.None || Document is not { } document)
            return;

        var finished = mode;
        var delta = moveDelta;
        EndDrag();

        if (finished == DragMode.Move)
        {
            if (delta != (0, 0))
                document.MoveSelection(delta.Column, delta.Row);
        }
        else if (finished == DragMode.PendingMove && startSlotWasSelected && document.SelectedSlots.Count > 1)
        {
            // A plain click on one key of a multi-selection narrows the selection to that key.
            document.SelectOnly(startSlot.Column, startSlot.Row);
        }
    }

    void OnSurfaceLostCapture(object sender, MouseEventArgs e) => EndDrag();

    void EndDrag()
    {
        if (mode == DragMode.None)
            return;
        mode = DragMode.None;
        moveDelta = (0, 0);
        Marquee.Visibility = Visibility.Collapsed;
        Cursor = null;
        Document?.ClearMovePreview();
        Surface.ReleaseMouseCapture();
    }

    void OnSurfaceRightMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Document is not { } document)
            return;

        Focus();
        var slot = SlotAt(e.GetPosition(Surface), document);
        if (!document.IsSelected(slot.Column, slot.Row))
            document.SelectOnly(slot.Column, slot.Row);
    }
}
