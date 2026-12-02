using StreamDecker.Core.Model;

namespace StreamDecker.Core.Editing;

public sealed record PageWrite(Page Page, byte[] Bytes);

/// <summary>Everything an apply will change on disk.</summary>
/// <param name="Images">New image files, keyed by absolute destination path.</param>
/// <param name="Deletes">Folder pages that no key opens any more.</param>
/// <param name="Conflicts">Pages in <paramref name="Writes"/> whose file changed on disk since it was loaded.</param>
public sealed record ApplyPlan(
    IReadOnlyList<PageWrite> Writes,
    IReadOnlyDictionary<string, PendingImage> Images,
    IReadOnlyList<Page> Deletes,
    IReadOnlyList<Page> Conflicts)
{
    public int ChangeCount => Writes.Count + Deletes.Count;
    public bool IsEmpty => ChangeCount == 0;

    public IReadOnlyCollection<Profile> Profiles =>
        Writes.Select(w => w.Page.Profile).Concat(Deletes.Select(p => p.Profile)).ToHashSet();
}
