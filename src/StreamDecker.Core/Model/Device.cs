namespace StreamDecker.Core.Model;

/// <summary>A physical or virtual deck, identified by the <c>Device</c> block shared by its profiles.</summary>
public sealed class Device
{
    public Device(string model, string uuid, string name, int columns, int rows, IReadOnlyList<Profile> profiles)
    {
        Model = model;
        Uuid = uuid;
        Name = name;
        Columns = columns;
        Rows = rows;
        Profiles = profiles;
    }

    public string Model { get; }
    public string Uuid { get; }
    public string Name { get; }
    public int Columns { get; }
    public int Rows { get; }

    /// <summary>In the order the Stream Deck app lists them.</summary>
    public IReadOnlyList<Profile> Profiles { get; }
}
