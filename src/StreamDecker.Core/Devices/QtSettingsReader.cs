using System.Buffers.Binary;
using System.Text;

namespace StreamDecker.Core.Devices;

/// <summary>
/// Decodes a QSettings "@Variant(...)" registry value (QDataStream) into
/// dictionaries, lists and primitives.
/// </summary>
public sealed class QtSettingsReader
{
    const string Prefix = "@Variant(";

    readonly byte[] data;
    int pos;

    QtSettingsReader(byte[] data) => this.data = data;

    /// <param name="registryValue">REG_BINARY holding UTF-16LE text whose chars are the stream bytes.</param>
    public static object? Decode(byte[] registryValue)
    {
        var text = Encoding.Unicode.GetString(registryValue).TrimEnd('\0');
        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
            throw new FormatException("Not a @Variant value.");
        var end = text.EndsWith(')') ? text.Length - 1 : text.Length;
        var bytes = new byte[end - Prefix.Length];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)text[Prefix.Length + i];
        return new QtSettingsReader(bytes).ReadVariant();
    }

    // QSettings writes with QDataStream::Qt_4_0, which has no per-variant null flag.
    object? ReadVariant() => ReadValue(ReadUInt32());

    // QMetaType ids
    object? ReadValue(uint type) => type switch
    {
        0 => null,
        1 => ReadByte() != 0,
        2 => (long)(int)ReadUInt32(),
        3 => (long)ReadUInt32(),
        4 => (long)ReadUInt64(),
        5 => (long)ReadUInt64(),
        6 => BitConverter.Int64BitsToDouble((long)ReadUInt64()),
        8 or 28 => ReadMap(),
        9 => ReadList(),
        10 => ReadString(),
        11 => ReadStringList(),
        12 => ReadByteArray(),
        19 => ReadInts(4), // QRect: x1, y1, x2, y2
        21 => ReadInts(2), // QSize: width, height
        25 => ReadInts(2), // QPoint: x, y
        _ => throw new FormatException($"Unsupported QVariant type {type} at offset {pos}."),
    };

    Dictionary<string, object?> ReadMap()
    {
        var count = ReadUInt32();
        var map = new Dictionary<string, object?>((int)count);
        for (var i = 0; i < count; i++)
        {
            var key = ReadString() ?? "";
            map[key] = ReadVariant();
        }
        return map;
    }

    List<object?> ReadList()
    {
        var count = ReadUInt32();
        var list = new List<object?>((int)count);
        for (var i = 0; i < count; i++)
            list.Add(ReadVariant());
        return list;
    }

    List<object?> ReadInts(int count)
    {
        var list = new List<object?>(count);
        for (var i = 0; i < count; i++)
            list.Add((long)(int)ReadUInt32());
        return list;
    }

    List<object?> ReadStringList()
    {
        var count = ReadUInt32();
        var list = new List<object?>((int)count);
        for (var i = 0; i < count; i++)
            list.Add(ReadString());
        return list;
    }

    string? ReadString()
    {
        var length = ReadLength();
        if (length < 0)
            return null;
        var s = Encoding.BigEndianUnicode.GetString(data, pos, length);
        pos += length;
        return s;
    }

    byte[]? ReadByteArray()
    {
        var length = ReadLength();
        if (length < 0)
            return null;
        var bytes = data.AsSpan(pos, length).ToArray();
        pos += length;
        return bytes;
    }

    // 0xFFFFFFFF = null, 0xFFFFFFFE = 64-bit length follows
    int ReadLength()
    {
        var length = ReadUInt32();
        if (length == 0xFFFFFFFF)
            return -1;
        if (length == 0xFFFFFFFE)
            return checked((int)ReadUInt64());
        return checked((int)length);
    }

    byte ReadByte() => data[pos++];

    uint ReadUInt32()
    {
        var v = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos));
        pos += 4;
        return v;
    }

    ulong ReadUInt64()
    {
        var v = BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(pos));
        pos += 8;
        return v;
    }
}
