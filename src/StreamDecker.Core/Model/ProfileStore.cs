using System.Collections.Concurrent;
using StreamDecker.Core.Devices;

namespace StreamDecker.Core.Model;

/// <summary>Every profile in a <c>ProfilesV3</c> directory, grouped by device.</summary>
public sealed class ProfileStore
{
    ProfileStore(string rootPath, IReadOnlyList<Device> devices, IReadOnlyList<LoadError> errors)
    {
        RootPath = rootPath;
        Devices = devices;
        Errors = errors;
    }

    public sealed record LoadError(string Path, string Message);

    public static string DefaultRootPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Elgato", "StreamDeck", "ProfilesV3");

    public string RootPath { get; }
    public IReadOnlyList<Device> Devices { get; }

    /// <summary>Profiles that could not be read; the rest of the store still loads.</summary>
    public IReadOnlyList<LoadError> Errors { get; }

    public IEnumerable<Profile> Profiles => Devices.SelectMany(d => d.Profiles);

    public static ProfileStore Load(string rootPath, DeviceRegistry? registry = null)
    {
        registry ??= DeviceRegistry.Empty;
        var loaded = new ConcurrentBag<Profile>();
        var errors = new ConcurrentBag<LoadError>();

        var folders = Directory.Exists(rootPath)
            ? Directory.GetDirectories(rootPath, "*" + Profile.FolderExtension)
            : [];

        Parallel.ForEach(folders, folder =>
        {
            try
            {
                loaded.Add(Profile.Load(folder));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            {
                errors.Add(new LoadError(folder, e.Message));
            }
        });

        var devices = loaded
            .GroupBy(p => (p.DeviceModel, p.DeviceUuid))
            .Select(group => BuildDevice(group.Key.DeviceModel, group.Key.DeviceUuid, [.. group], registry))
            .OrderBy(d => d.Uuid != registry.PreferredDeviceUuid)
            .ThenBy(d => d.Model == DeviceModels.VirtualModel)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ProfileStore(rootPath, devices, [.. errors.OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase)]);
    }

    static Device BuildDevice(string model, string uuid, List<Profile> profiles, DeviceRegistry registry)
    {
        var entry = registry.Find(uuid);
        var known = DeviceModels.Find(model);

        var columns = Math.Max(known?.Columns ?? 0, entry?.Columns ?? 0);
        var rows = Math.Max(known?.Rows ?? 0, entry?.Rows ?? 0);
        foreach (var key in profiles.SelectMany(p => p.AllPages).SelectMany(p => p.Actions()))
        {
            columns = Math.Max(columns, key.Column + 1);
            rows = Math.Max(rows, key.Row + 1);
        }

        var name = entry?.Name ?? known?.ProductName ?? model;
        if (name.Length == 0)
            name = "Unknown device";

        var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (entry is not null)
        {
            for (var i = 0; i < entry.ProfileOrder.Count; i++)
                rank.TryAdd(entry.ProfileOrder[i], i);
        }

        var ordered = profiles
            .OrderBy(p => rank.GetValueOrDefault(p.Id, int.MaxValue))
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Id, StringComparer.Ordinal)
            .ToList();

        return new Device(model, uuid, name, Math.Max(columns, 1), Math.Max(rows, 1), ordered);
    }
}
