using System.IO.Compression;

namespace OpenCity.Sim.Tests;

/// <summary>What a browser reads and writes by hand is what the library reads and writes everywhere else.</summary>
public class DeflateTests
{
    [Theory]
    [InlineData("small.city.gz")]
    [InlineData("roads.city.gz")]
    [InlineData("transit.city.gz")]
    public void Unpacks_the_demo_cities_as_the_library_does(string name)
    {
        using var from = typeof(DemoSave).Assembly.GetManifestResourceStream(name)!;
        using var packed = new MemoryStream();
        from.CopyTo(packed);
        packed.Position = 0;
        using var lib = new MemoryStream();
        new GZipStream(packed, CompressionMode.Decompress).CopyTo(lib);
        var bytes = packed.ToArray();
        Assert.True(Deflate.Unpack(bytes, Deflate.GZipHeader(bytes)).AsSpan().SequenceEqual(lib.ToArray()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(65535)]
    [InlineData(200_000)]
    public void Reads_both_ways_whichever_side_wrote(int size)
    {
        var plain = new byte[size];
        for (var i = 0; i < size; i++) plain[i] = (byte)(i % 7 * (i >> 9));
        foreach (var level in new[] { CompressionLevel.Fastest, CompressionLevel.SmallestSize, CompressionLevel.NoCompression })
        {
            using var lib = new MemoryStream();
            using (var d = new DeflateStream(lib, level, true)) d.Write(plain);
            if (lib.Length > 0) Assert.Equal(plain, Deflate.Unpack(lib.ToArray(), 0));
        }
        using var stored = new MemoryStream();
        using (var w = new Deflate.Stored(stored)) w.Write(plain);
        Assert.Equal(plain, Deflate.Unpack(stored.ToArray(), 0));
        using var back = new MemoryStream();
        new DeflateStream(new MemoryStream(stored.ToArray()), CompressionMode.Decompress).CopyTo(back);
        Assert.Equal(plain, back.ToArray());
    }
}
