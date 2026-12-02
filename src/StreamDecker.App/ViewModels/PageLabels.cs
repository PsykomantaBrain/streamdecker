using StreamDecker.Core.Model;

namespace StreamDecker.App.ViewModels;

public static class PageLabels
{
    public static string ForTopLevel(Page page, int index) =>
        page.Name.Length > 0 ? $"{index + 1}  {page.Name}" : (index + 1).ToString();

    public static string ForTopLevel(Page page, Profile profile)
    {
        if (page == profile.DefaultPage)
            return "Default page";
        var index = profile.Pages.ToList().IndexOf(page);
        if (index < 0)
            return "Unlinked page";
        return page.Name.Length > 0 ? $"Page {index + 1} · {page.Name}" : $"Page {index + 1}";
    }

    /// <summary>Folders have no name of their own; the title of the key that opens them stands in.</summary>
    public static string ForFolder(Page folder)
    {
        var title = folder.Opener?.Title ?? "";
        var singleLine = string.Join(' ', title.Split(['\r', '\n', ' '], StringSplitOptions.RemoveEmptyEntries));
        if (singleLine.Length > 0)
            return singleLine;
        return folder.Opener is { } key ? $"Folder ({key.Column + 1},{key.Row + 1})" : "Folder";
    }
}
