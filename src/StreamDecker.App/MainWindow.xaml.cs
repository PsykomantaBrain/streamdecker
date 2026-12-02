using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AvalonDock.Layout;
using StreamDecker.App.ViewModels;

namespace StreamDecker.App;

public partial class MainWindow : Window
{
    readonly MainViewModel viewModel;

    public MainWindow()
    {
        InitializeComponent();

        viewModel = new MainViewModel(Environment.GetEnvironmentVariable("STREAMDECKER_STORE"));
        DataContext = viewModel;
        // Content declared inside LayoutAnchorable does not inherit the window's DataContext.
        ProfilesPane.DataContext = viewModel;
        InspectorPane.DataContext = viewModel.Inspector;

        InputBindings.Add(new KeyBinding(viewModel.ReloadCommand, Key.F5, ModifierKeys.None));
        Loaded += async (_, _) =>
        {
            await viewModel.ReloadAsync();
            OpenByName(Environment.GetCommandLineArgs().Skip(1));
        };
    }

    /// <summary>Opens the named profiles side by side; names come from the command line.</summary>
    void OpenByName(IEnumerable<string> profileNames)
    {
        var first = true;
        foreach (var name in profileNames)
        {
            var match = viewModel.Devices
                .SelectMany(d => d.Children.OfType<ProfileNode>())
                .FirstOrDefault(p => string.Equals(p.Profile.Name, name, StringComparison.OrdinalIgnoreCase) && viewModel.CanOpen(p.Profile));
            if (match is null)
                continue;

            var document = viewModel.Open(match.Device, match.Profile);
            if (!first)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => MoveToNewColumn(document));
            first = false;
        }
    }

    void OnTreeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ProfileTree.SelectedItem is ProfileNode or PageNode)
            e.Handled = OpenSelected(toSide: false);
    }

    void OnTreeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            e.Handled = OpenSelected(toSide: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
    }

    void OnTreeRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        for (var element = e.OriginalSource as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element is TreeViewItem item)
            {
                item.IsSelected = true;
                return;
            }
        }
    }

    void OnOpenClick(object sender, RoutedEventArgs e) => OpenSelected(toSide: false);

    void OnOpenToSideClick(object sender, RoutedEventArgs e) => OpenSelected(toSide: true);

    bool OpenSelected(bool toSide)
    {
        DeckDocumentViewModel document;
        switch (ProfileTree.SelectedItem)
        {
            case ProfileNode node when viewModel.CanOpen(node.Profile):
                document = viewModel.Open(node.Device, node.Profile);
                break;
            case PageNode node:
                document = viewModel.Open(node.Device, node.Page.Profile, node.Page);
                break;
            default:
                return false;
        }

        if (toSide)
        {
            // The LayoutDocument for a newly added view model exists only after the docking manager has synced.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => MoveToNewColumn(document));
        }
        return true;
    }

    void MoveToNewColumn(DeckDocumentViewModel document)
    {
        var layoutDocument = Dock.Layout.Descendents().OfType<LayoutDocument>().FirstOrDefault(d => d.Content == document);
        if (layoutDocument?.Parent is not LayoutDocumentPane pane || pane.ChildrenCount < 2)
            return;

        pane.Children.Remove(layoutDocument);
        var column = new LayoutDocumentPane(layoutDocument);

        if (pane.Parent is LayoutDocumentPaneGroup { Orientation: Orientation.Horizontal } group)
        {
            group.Children.Insert(group.IndexOfChild(pane) + 1, column);
        }
        else
        {
            var parent = pane.Parent;
            var newGroup = new LayoutDocumentPaneGroup { Orientation = Orientation.Horizontal };
            parent.ReplaceChild(pane, newGroup);
            newGroup.Children.Add(pane);
            newGroup.Children.Add(column);
        }

        layoutDocument.IsActive = true;
    }
}
