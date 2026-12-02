using System.Text;
using StreamDecker.Core.IO;
using StreamDecker.Core.Model;

namespace StreamDecker.Core.Tests;

public class ManifestJsonTests
{
    [Theory]
    [InlineData("""{"Controllers":[{"Actions":null,"Type":"Keypad"}],"Icon":"","Name":""}""")]
    [InlineData("""{"FontStyle":"\u000b","Other":"\b\t\n\f\r","Quote":"a\"b\\c","Path":"Images/A.png"}""")]
    [InlineData("""{"Title":"Lüftung ✈ 日本","Size":12,"Ratio":0.5,"Big":4280493095,"Neg":-1,"On":true,"Off":false}""")]
    [InlineData("""{"Nested":{"Empty":{},"List":[],"Mixed":[1,"two",null,{"k":[[]]}]}}""")]
    public void Unmodified_manifest_round_trips_byte_identical(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        Assert.Equal(bytes, ManifestJson.Serialize(ManifestJson.Parse(bytes)));
    }

    /// <summary>
    /// Read-only check against the installed profiles. Set STREAMDECKER_LIVE_STORE=1 to run it.
    /// </summary>
    [Fact]
    public void Live_store_round_trips_byte_identical()
    {
        if (Environment.GetEnvironmentVariable("STREAMDECKER_LIVE_STORE") != "1")
            return;

        var mismatches = Directory
            .EnumerateFiles(ProfileStore.DefaultRootPath, "manifest.json", SearchOption.AllDirectories)
            .Where(path =>
            {
                var bytes = File.ReadAllBytes(path);
                return !bytes.AsSpan().SequenceEqual(ManifestJson.Serialize(ManifestJson.Parse(bytes)));
            })
            .ToList();

        Assert.Empty(mismatches);
    }
}
