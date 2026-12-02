using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using StreamDecker.App.Imaging;
using StreamDecker.Core.Model;

namespace StreamDecker.App.ViewModels;

/// <summary>One grid position on a page; <see cref="Action"/> is null for an empty slot.</summary>
public partial class KeySlotViewModel : ObservableObject
{
    // Title sizes are points on a 72-unit key canvas.
    const double PointsToUnits = 96.0 / 72.0;
    const double DefaultFontPoints = 12;

    public KeySlotViewModel(int column, int row, KeyAction? action, KeyImageCache images)
    {
        Column = column;
        Row = row;
        Action = action;
        if (action is null)
            return;

        Image = images.Get(action.ImagePath);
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
        TitleWeight = ContainsAny(style, "Bold", "Fett") ? FontWeights.Bold : FontWeights.Normal;
        TitleStyle = ContainsAny(style, "Italic", "Kursiv") ? FontStyles.Italic : FontStyles.Normal;
        TitleDecorations = action.FontUnderline ? TextDecorations.Underline : null;
        TitleFontFamily = action.FontFamily.Length > 0 ? new FontFamily(action.FontFamily) : DefaultFontFamily;
    }

    static readonly FontFamily DefaultFontFamily = new("Arial");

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

    static bool ContainsAny(string text, params string[] words) =>
        words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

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
