using Microsoft.Win32;

namespace StreamDecker.Core.Devices;

/// <summary>Per-device settings the Stream Deck app keeps in the registry rather than in profiles.</summary>
public sealed record DeviceRegistryEntry(
    string DeviceUuid,
    string? Name,
    IReadOnlyList<string> ProfileOrder,
    string? PreferredProfileId,
    int? Columns,
    int? Rows);

public sealed class DeviceRegistry
{
    public const string KeyPath = @"Software\Elgato Systems GmbH\StreamDeck";

    readonly Dictionary<string, DeviceRegistryEntry> entries;

    DeviceRegistry(Dictionary<string, DeviceRegistryEntry> entries) => this.entries = entries;

    public static DeviceRegistry Empty { get; } = new(new Dictionary<string, DeviceRegistryEntry>());

    public string? PreferredDeviceUuid { get; private init; }

    public DeviceRegistryEntry? Find(string deviceUuid) => entries.GetValueOrDefault(deviceUuid);

    /// <summary>Reads the live registry; returns <see cref="Empty"/> when the value is missing or unreadable.</summary>
    public static DeviceRegistry ReadCurrentUser()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue("Devices") is byte[] blob ? Decode(blob) : Empty;
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            return Empty;
        }
    }

    public static DeviceRegistry Decode(byte[] devicesValue)
    {
        var entries = new Dictionary<string, DeviceRegistryEntry>(StringComparer.OrdinalIgnoreCase);
        if (QtSettingsReader.Decode(devicesValue) is not Dictionary<string, object?> root)
            return Empty;

        foreach (var (uuid, value) in root)
        {
            if (value is not Dictionary<string, object?> device)
                continue;

            var info = device.GetValueOrDefault("ESDProfilesInfo") as Dictionary<string, object?>;
            var order = (info?.GetValueOrDefault("ESDProfilesSorting") as string ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            int? columns = null, rows = null;
            if (device.GetValueOrDefault("Keypad") is Dictionary<string, object?> keypad
                && keypad.GetValueOrDefault("map_dev_crop_layout") is List<object?> { Count: 2 } size
                && size[0] is long width && size[1] is long height)
            {
                columns = (int)width;
                rows = (int)height;
            }

            entries[uuid] = new DeviceRegistryEntry(
                uuid,
                device.GetValueOrDefault("DeviceName") as string,
                order,
                info?.GetValueOrDefault("ESDProfilesPreferred") as string,
                columns,
                rows);
        }

        return new DeviceRegistry(entries) { PreferredDeviceUuid = root.GetValueOrDefault("PreferredDevice") as string };
    }
}
