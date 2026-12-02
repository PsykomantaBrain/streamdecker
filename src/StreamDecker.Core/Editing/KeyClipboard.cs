using System.Text.Json.Nodes;

namespace StreamDecker.Core.Editing;

/// <summary>An image that a manifest references but that may not be at its final path yet.</summary>
/// <param name="SourcePath">Existing file to copy from; null when <paramref name="Bytes"/> is set.</param>
public sealed record PendingImage(string? SourcePath, byte[]? Bytes)
{
    public static PendingImage FromFile(string path) => new(path, null);
    public static PendingImage FromBytes(byte[] bytes) => new(null, bytes);

    public byte[] Read() => Bytes ?? File.ReadAllBytes(SourcePath!);
}

/// <summary>Copied keys, detached from the pages they came from.</summary>
public sealed class ClipboardPayload
{
    public ClipboardPayload(IReadOnlyList<ClipboardItem> items) => Items = items;

    public IReadOnlyList<ClipboardItem> Items { get; }
}

/// <param name="Column">Offset from the left-most copied key.</param>
/// <param name="Row">Offset from the top-most copied key.</param>
/// <param name="Images">Source of each <c>Images/…</c> path the action references.</param>
/// <param name="Folder">Contents of the folder this key opens, when it is a folder action.</param>
public sealed record ClipboardItem(
    int Column,
    int Row,
    JsonObject Json,
    IReadOnlyDictionary<string, PendingImage> Images,
    ClipboardPage? Folder);

/// <param name="Children">Nested folders, keyed by the page id their opener refers to.</param>
public sealed record ClipboardPage(
    JsonObject Manifest,
    IReadOnlyDictionary<string, PendingImage> Images,
    IReadOnlyDictionary<string, ClipboardPage> Children);

public sealed record PasteResult(int Placed, int Skipped);
