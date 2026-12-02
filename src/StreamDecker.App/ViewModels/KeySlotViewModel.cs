using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using StreamDecker.Core.Model;

namespace StreamDecker.App.ViewModels;

/// <summary>One grid position on a page; <see cref="Action"/> is null for an empty slot.</summary>
public partial class KeySlotViewModel : ObservableObject
{
    // Title sizes are points on a 72-unit key canvas.
    const double PointsToUnits = 96.0 / 72.0;
    const double DefaultFontPoints = 12;

    static readonly FontFamily DefaultFontFamily = new("Arial");

    public KeySlotViewModel(int column, int row, KeyAction? action, ImageSource? image)
    {
        Column = column;
        Row = row;
        Action = action;
        if (action is null)
            return;

        Image = image;
        Title = action.ShowTitle ? action.Title : "";
        FallbackLabel = Image is null && Title.Length == 0 ? action.Name : "";
        TitleFontSize = Math.Max(1, (action.FontSize ?? DefaultFontPoints) * PointsToUnits);
        TitleBrush = ParseBrush(action.TitleColor);
        TitleAlignment = action.TitleAlignment switch
        {
            "top" => VerticalAlignment.Top,
            "bottom" => VerticalAlignment.Bottom,
            _ => VerticalAlignment.Center,
        };

        var style = action.FontStyle;
        TitleWeight = FontStyleNames.IsBold(style) ? FontWeights.Bold : FontWeights.Normal;
        TitleStyle = FontStyleNames.IsItalic(style) ? FontStyles.Italic : FontStyles.Normal;
        TitleDecorations = action.FontUnderline ? TextDecorations.Underline : null;
        TitleFontFamily = action.FontFamily.Length > 0 ? new FontFamily(action.FontFamily) : DefaultFontFamily;
    }

    public int Column { get; }
    public int Row { get; }
    public KeyAction? Action { get; }
    public bool HasAction => Action is not null;

    public ImageSource? Image { get; }
    public string Title { get; } = "";

    /// <summary>Action name, shown when the key has neither an image nor a title of its own.</summary>
    public string FallbackLabel { get; } = "";

    public double TitleFontSize { get; } = DefaultFontPoints * PointsToUnits;
    public Brush TitleBrush { get; } = Brushes.White;
    public VerticalAlignment TitleAlignment { get; } = VerticalAlignment.Center;
    public FontWeight TitleWeight { get; } = FontWeights.Normal;
    public FontStyle TitleStyle { get; } = FontStyles.Normal;
    public TextDecorationCollection? TitleDecorations { get; }
    public FontFamily TitleFontFamily { get; } = DefaultFontFamily;

    public bool IsFolder => Action?.Uuid == KeyAction.OpenFolderUuid;
    public bool IsBack => Action?.Uuid == KeyAction.BackToParentUuid;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Highlighted while a drag would drop a key here.</summary>
    [ObservableProperty]
    public partial bool IsDropTarget { get; set; }

    static Brush ParseBrush(string color)
    {
        if (color.Length == 0)
            return Brushes.White;
        try
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }
        catch (FormatException)
        {
            return Brushes.White;
        }
    }
}

/// <summary>The free-text <c>FontStyle</c> values Stream Deck stores, e.g. "Bold", "Bold Italic", "Fett".</summary>
public static class FontStyleNames
{
    public static bool IsBold(string style) => ContainsAny(style, "Bold", "Fett");

    public static bool IsItalic(string style) => ContainsAny(style, "Italic", "Kursiv");

    public static string Compose(bool bold, bool italic) => (bold, italic) switch
    {
        (true, true) => "Bold Italic",
        (true, false) => "Bold",
        (false, true) => "Italic",
        _ => "Regular",
    };

    static bool ContainsAny(string text, params string[] words) =>
        words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
}
