namespace StreamDecker.Core.Devices;

public sealed record DeviceModel(string Code, string ProductName, int Columns, int Rows, int Dials = 0);

public static class DeviceModels
{
    public const string VirtualModel = "UI Stream Deck";

    // Keyed by the first five characters of Device.Model; the trailing digits are hardware revisions.
    static readonly Dictionary<string, DeviceModel> ByPrefix = new(StringComparer.OrdinalIgnoreCase)
    {
        ["20GAA"] = new("20GAA", "Stream Deck", 5, 3),
        ["20GBA"] = new("20GBA", "Stream Deck MK.2", 5, 3),
        ["20GAI"] = new("20GAI", "Stream Deck Mini", 3, 2),
        ["20GAT"] = new("20GAT", "Stream Deck XL", 8, 4),
        ["20GBF"] = new("20GBF", "Stream Deck Pedal", 3, 1),
        ["20GBJ"] = new("20GBJ", "Stream Deck Neo", 4, 2),
        ["20GBD"] = new("20GBD", "Stream Deck +", 4, 2, Dials: 4),
        ["20GBX"] = new("20GBX", "Stream Deck + XL", 9, 4, Dials: 6),
    };

    public static DeviceModel? Find(string modelCode)
    {
        if (string.Equals(modelCode, VirtualModel, StringComparison.OrdinalIgnoreCase))
            return new DeviceModel(VirtualModel, "Virtual Stream Deck", 0, 0);
        return modelCode.Length >= 5 && ByPrefix.TryGetValue(modelCode[..5], out var model) ? model : null;
    }
}
