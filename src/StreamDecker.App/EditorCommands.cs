using System.Windows.Input;

namespace StreamDecker.App;

/// <summary>Commands beyond the stock <see cref="ApplicationCommands"/>; handled by the main window.</summary>
public static class EditorCommands
{
    public static RoutedUICommand PasteAppearance { get; } = Create("Paste Appearance", nameof(PasteAppearance), Key.V, ModifierKeys.Control | ModifierKeys.Shift);
    public static RoutedUICommand PasteSettings { get; } = Create("Paste Settings", nameof(PasteSettings), Key.V, ModifierKeys.Control | ModifierKeys.Alt);
    public static RoutedUICommand Apply { get; } = Create("Apply to Stream Deck", nameof(Apply), Key.S, ModifierKeys.Control);
    public static RoutedUICommand Reload { get; } = Create("Reload from Disk", nameof(Reload), Key.F5, ModifierKeys.None);

    static RoutedUICommand Create(string text, string name, Key key, ModifierKeys modifiers) =>
        new(text, name, typeof(EditorCommands), [new KeyGesture(key, modifiers)]);
}
