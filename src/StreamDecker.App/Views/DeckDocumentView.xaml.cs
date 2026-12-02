using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using StreamDecker.App.ViewModels;

namespace StreamDecker.App.Views;

public partial class DeckDocumentView : UserControl
{
    public DeckDocumentView()
    {
        InitializeComponent();
    }

    void OnSlotsMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not DeckDocumentViewModel document)
            return;

        var slot = (e.OriginalSource as FrameworkElement)?.DataContext as KeySlotViewModel;
        if (slot is not null && e.ClickCount == 2)
            document.Activate(slot);
        else
            document.SelectedSlot = slot is { HasAction: true } ? slot : null;
    }
}
