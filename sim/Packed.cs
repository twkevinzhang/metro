using System.IO.Compression;

namespace OpenCity.Sim;

/// <summary>Long lists of small numbers for a save, as few bytes as they come to. What another version wrote is taken for nothing.</summary>
internal static class Packed
{
    private const byte Version = 1;

    public static byte[] Write(Action<BinaryWriter> write)
    {
        using var into = new MemoryStream();
        into.WriteByte(Version);
        using (var small = new DeflateStream(into, CompressionLevel.Fastest))
        using (var w = new BinaryWriter(small)) write(w);
        return into.ToArray();
    }

    public static void Read(byte[]? saved, Action<BinaryReader> read)
    {
        if (saved is not [Version, ..]) return;
        using var from = new MemoryStream(saved, 1, saved.Length - 1);
        using var r = new BinaryReader(new DeflateStream(from, CompressionMode.Decompress));
        read(r);
    }
}
