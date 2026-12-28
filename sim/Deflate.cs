using System.IO.Compression;

namespace OpenCity.Sim;

/// <summary>
/// Compression for saves. A browser has no native library for it, so there the bytes are unpacked by hand and written unpacked;
/// both are the same format, and a save made in one place opens in the other.
/// </summary>
internal static class Deflate
{
    public static Stream Reader(Stream from) =>
        OperatingSystem.IsBrowser() ? new MemoryStream(Unpack(Bytes(from), 0), false) : new DeflateStream(from, CompressionMode.Decompress);

    public static Stream GZipReader(Stream from)
    {
        if (!OperatingSystem.IsBrowser()) return new GZipStream(from, CompressionMode.Decompress);
        var all = Bytes(from);
        return new MemoryStream(Unpack(all, GZipHeader(all)), false);
    }

    public static Stream Writer(Stream into) => OperatingSystem.IsBrowser() ? new Stored(into) : new DeflateStream(into, CompressionLevel.Fastest);

    private static byte[] Bytes(Stream from)
    {
        using var all = new MemoryStream();
        from.CopyTo(all);
        return all.ToArray();
    }

    internal static int GZipHeader(byte[] b)
    {
        if (b is not [0x1f, 0x8b, 8, var flags, ..]) throw new InvalidDataException("not gzip");
        var at = 10;
        if ((flags & 4) != 0) at += 2 + b[at] + (b[at + 1] << 8);
        for (var name = flags & 24; name != 0; name &= name - 1)
            while (b[at++] != 0) { }
        return (flags & 2) != 0 ? at + 2 : at;
    }

    private static ReadOnlySpan<ushort> LengthBase => [3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258];
    private static ReadOnlySpan<byte> LengthBits => [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0];
    private static ReadOnlySpan<ushort> DistanceBase => [1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577];
    private static ReadOnlySpan<byte> CodeOrder => [16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15];

    /// <summary>RFC 1951, from <paramref name="at"/> up to its last block.</summary>
    internal static byte[] Unpack(byte[] from, int at)
    {
        var bits = new Bits(from, at);
        var into = new byte[Math.Max(1024, from.Length * 4)];
        var n = 0;
        void Room(int more)
        {
            if (n + more > into.Length) Array.Resize(ref into, Math.Max(into.Length * 2, n + more));
        }
        bool last;
        do
        {
            last = bits.Take(1) == 1;
            var kind = bits.Take(2);
            if (kind == 0)
            {
                var size = bits.Stored(out var start);
                Room(size);
                Array.Copy(from, start, into, n, size);
                n += size;
                continue;
            }
            if (kind == 3) throw new InvalidDataException("deflate block");
            var (letters, distances) = kind == 1 ? Fixed() : Tables(bits);
            while (true)
            {
                var s = letters.Next(bits);
                if (s == 256) break;
                if (s < 256)
                {
                    Room(1);
                    into[n++] = (byte)s;
                    continue;
                }
                s -= 257;
                var length = LengthBase[s] + bits.Take(LengthBits[s]);
                var d = distances.Next(bits);
                var back = DistanceBase[d] + bits.Take(d < 4 ? 0 : d / 2 - 1);
                if (back > n) throw new InvalidDataException("deflate distance");
                Room(length);
                if (back >= length) Array.Copy(into, n - back, into, n, length);
                else for (var i = 0; i < length; i++) into[n + i] = into[n + i - back];
                n += length;
            }
        }
        while (!last);
        Array.Resize(ref into, n);
        return into;
    }

    private static (Codes, Codes) Fixed()
    {
        var l = new byte[288];
        for (var i = 0; i < 288; i++) l[i] = (byte)(i < 144 ? 8 : i < 256 ? 9 : i < 280 ? 7 : 8);
        var d = new byte[30];
        Array.Fill(d, (byte)5);
        return (new(l), new(d));
    }

    private static (Codes, Codes) Tables(Bits bits)
    {
        var (letters, distances, codes) = (bits.Take(5) + 257, bits.Take(5) + 1, bits.Take(4) + 4);
        var small = new byte[19];
        for (var i = 0; i < codes; i++) small[CodeOrder[i]] = (byte)bits.Take(3);
        var code = new Codes(small);
        var all = new byte[letters + distances];
        for (var i = 0; i < all.Length;)
        {
            var s = code.Next(bits);
            if (s < 16)
            {
                all[i++] = (byte)s;
                continue;
            }
            var value = s == 16 ? all[i - 1] : (byte)0;
            var times = s switch { 16 => 3 + bits.Take(2), 17 => 3 + bits.Take(3), _ => 11 + bits.Take(7) };
            while (times-- > 0) all[i++] = value;
        }
        return (new(all[..letters]), new(all[letters..]));
    }

    private sealed class Bits(byte[] from, int at)
    {
        private uint _held;
        private int _count;

        public int Take(int n)
        {
            Fill(n);
            var v = (int)(_held & ((1u << n) - 1));
            Drop(n);
            return v;
        }

        /// <summary>The next 15 bits, with zeros past the end.</summary>
        public int Peek()
        {
            Fill(15);
            return (int)(_held & 0x7fff);
        }

        public void Drop(int n)
        {
            if (n > _count) throw new InvalidDataException("deflate ends early");
            _held >>= n;
            _count -= n;
        }

        private void Fill(int n)
        {
            while (_count < n && at < from.Length)
            {
                _held |= (uint)from[at++] << _count;
                _count += 8;
            }
        }

        public int Stored(out int start)
        {
            Drop(_count & 7);
            at -= _count / 8;
            (_held, _count) = (0, 0);
            var size = from[at] | from[at + 1] << 8;
            start = at + 4;
            at = start + size;
            return size;
        }
    }

    /// <summary>Looks a code up by the next 15 bits at once.</summary>
    private sealed class Codes
    {
        private readonly ushort[] _by = new ushort[1 << 15];

        public Codes(byte[] lengths)
        {
            var code = 0;
            for (var len = 1; len <= 15; len++, code <<= 1)
                for (var s = 0; s < lengths.Length; s++)
                {
                    if (lengths[s] != len) continue;
                    // codes come first bit first, the other way round from the numbers they are held in
                    var turned = 0;
                    for (var i = 0; i < len; i++) turned |= (code >> i & 1) << (len - 1 - i);
                    for (var i = turned; i < _by.Length; i += 1 << len) _by[i] = (ushort)(s << 4 | len);
                    code++;
                }
        }

        public int Next(Bits bits)
        {
            var hit = _by[bits.Peek()];
            if (hit == 0) throw new InvalidDataException("deflate code");
            bits.Drop(hit & 15);
            return hit >> 4;
        }
    }

    /// <summary>Deflate with nothing squeezed: blocks of bytes as they are.</summary>
    internal sealed class Stored(Stream into) : MemoryStream
    {
        private bool _done;

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_done)
            {
                _done = true;
                var all = ToArray();
                var at = 0;
                do
                {
                    var n = Math.Min(65535, all.Length - at);
                    into.Write([(byte)(at + n == all.Length ? 1 : 0), (byte)n, (byte)(n >> 8), (byte)~n, (byte)(~n >> 8)]);
                    into.Write(all, at, n);
                    at += n;
                }
                while (at < all.Length);
            }
            base.Dispose(disposing);
        }
    }
}
