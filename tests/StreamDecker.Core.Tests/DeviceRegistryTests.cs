using System.Buffers.Binary;
using System.Text;
using StreamDecker.Core.Devices;

namespace StreamDecker.Core.Tests;

public class DeviceRegistryTests
{
    [Fact]
    public void Decodes_names_order_and_virtual_grid()
    {
        var blob = new QtBlob()
            .Map(3)
            .Key("@(1)[4057/108/ABC]").Map(2)
                .Key("DeviceName").String("Deck Alpha")
                .Key("ESDProfilesInfo").Map(2)
                    .Key("ESDProfilesPreferred").String("bbbb")
                    .Key("ESDProfilesSorting").String("bbbb,aaaa")
            .Key("virtual-1").Map(2)
                .Key("DeviceName").String("Virtual 1")
                .Key("Keypad").Map(1)
                    .Key("map_dev_crop_layout").Size(8, 6)
            .Key("PreferredDevice").String("@(1)[4057/108/ABC]")
            .ToRegistryValue();

        var registry = DeviceRegistry.Decode(blob);

        var alpha = registry.Find("@(1)[4057/108/ABC]");
        Assert.NotNull(alpha);
        Assert.Equal("Deck Alpha", alpha.Name);
        Assert.Equal(["bbbb", "aaaa"], alpha.ProfileOrder);
        Assert.Equal("bbbb", alpha.PreferredProfileId);
        Assert.Null(alpha.Columns);

        var virtualDeck = registry.Find("virtual-1");
        Assert.NotNull(virtualDeck);
        Assert.Equal(8, virtualDeck.Columns);
        Assert.Equal(6, virtualDeck.Rows);
        Assert.Empty(virtualDeck.ProfileOrder);

        Assert.Equal("@(1)[4057/108/ABC]", registry.PreferredDeviceUuid);
    }

    [Fact]
    public void Rejects_values_that_are_not_variants()
    {
        Assert.Throws<FormatException>(() => QtSettingsReader.Decode(Encoding.Unicode.GetBytes("plain text")));
    }

    /// <summary>Builds a QDataStream (Qt_4_0) variant the way QSettings stores it in the registry.</summary>
    sealed class QtBlob
    {
        readonly List<byte> bytes = [];

        public QtBlob Map(int count) => UInt(8).UInt((uint)count);
        public QtBlob Key(string key) => RawString(key);
        public QtBlob String(string value) => UInt(10).RawString(value);
        public QtBlob Size(int width, int height) => UInt(21).UInt((uint)width).UInt((uint)height);

        public byte[] ToRegistryValue()
        {
            var text = new StringBuilder("@Variant(");
            foreach (var b in bytes)
                text.Append((char)b);
            text.Append(')');
            return Encoding.Unicode.GetBytes(text.ToString());
        }

        QtBlob RawString(string value)
        {
            var encoded = Encoding.BigEndianUnicode.GetBytes(value);
            UInt((uint)encoded.Length);
            bytes.AddRange(encoded);
            return this;
        }

        QtBlob UInt(uint value)
        {
            Span<byte> buffer = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
            bytes.AddRange(buffer);
            return this;
        }
    }
}
