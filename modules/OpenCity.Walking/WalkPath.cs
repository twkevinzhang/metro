namespace OpenCity.Sim;

/// <summary>Where a walk crosses a road: from which metre of it to which, and over the arm of which junction. Without an arm it is between junctions.</summary>
/// <param name="Bridge">By a footbridge: whoever takes it waits for nobody, but has stairs to climb.</param>
public readonly record struct Crossing(float From, float To, int Cell, int Arm, bool Bridge = false)
{
    /// <summary>Physics seconds that the stairs of a footbridge take.</summary>
    public const float BridgeSeconds = 20;

    public bool Midway => Arm < 0;
}

/// <summary>The way somebody goes on foot, in metres on the map.</summary>
public sealed class WalkPath
{
    /// <summary>Half of the stretch over which a turn is rounded off.</summary>
    private const float Round = 0.7f;

    private readonly float[] _x, _z, _s;
    private readonly Crossing[] _crossings;

    /// <summary>The cells of street it leads over, with a mark for each of how it looked.</summary>
    internal readonly (int Cell, int Look)[] Cells;

    internal WalkPath(float[] x, float[] z, float[] s, Crossing[] crossings, (int, int)[] cells) => (_x, _z, _s, _crossings, Cells) = (x, z, s, crossings, cells);

    /// <summary>Metres from one end to the other.</summary>
    public float Length => _s[^1];

    public ReadOnlySpan<Crossing> Crossings => _crossings;

    /// <summary>Physics seconds somebody takes who does not wait at the crossings.</summary>
    public float Seconds => Math.Max(Grid.CellMeters, Length) / WalkingDistance.Speed + Stairs(Length);

    /// <summary>Physics seconds somebody has spent on stairs who is so many metres along.</summary>
    internal float Stairs(float along)
    {
        var seconds = 0f;
        foreach (var c in _crossings)
            if (c.Bridge && c.To <= along) seconds += Crossing.BridgeSeconds;
        return seconds;
    }

    /// <summary>How far up a footbridge somebody is who is so many metres along: 0 on the ground, 1 on the deck. They go up and down within the stairs at either end.</summary>
    public float Up(float along)
    {
        const float stairs = 1;
        foreach (var c in _crossings)
            if (c.Bridge && along > c.From && along < c.To) return Math.Min(1, Math.Min(along - c.From, c.To - along) / stairs);
        return 0;
    }

    /// <summary>The share of the cells it leads over that are walkways.</summary>
    internal float On(bool[] walkways) => Cells.Length == 0 ? 0 : Cells.Count(c => walkways[c.Cell]) / (float)Cells.Length;

    /// <summary>The corners it is made of.</summary>
    public IEnumerable<(float X, float Z)> Corners => _x.Zip(_z);

    /// <summary>The same way home.</summary>
    public WalkPath Reversed()
    {
        var (n, all) = (_x.Length, Length);
        float[] x = new float[n], z = new float[n], s = new float[n];
        for (var i = 0; i < n; i++) (x[i], z[i], s[i]) = (_x[n - 1 - i], _z[n - 1 - i], all - _s[n - 1 - i]);
        var crossings = new Crossing[_crossings.Length];
        for (var i = 0; i < crossings.Length; i++)
        {
            var c = _crossings[^(i + 1)];
            crossings[i] = c with { From = all - c.To, To = all - c.From };
        }
        return new(x, z, s, crossings, Cells);
    }

    /// <summary>The place so many metres along, so far to the right of the middle of the way, and which way one faces there (0 = east, a quarter = south).</summary>
    public (float X, float Z, float Heading) At(float s, float aside = 0)
    {
        var (ax, az) = Raw(s - Round, aside);
        var (bx, bz) = Raw(s + Round, aside);
        return ((ax + bx) / 2, (az + bz) / 2, MathF.Atan2(bz - az, bx - ax));
    }

    private (float X, float Z) Raw(float s, float aside)
    {
        s = Math.Clamp(s, 0, Length);
        var i = Array.BinarySearch(_s, s);
        if (i < 0) i = ~i - 1;
        i = Math.Clamp(i, 0, _s.Length - 2);
        var span = _s[i + 1] - _s[i];
        float dx = (_x[i + 1] - _x[i]) / span, dz = (_z[i + 1] - _z[i]) / span;
        return (_x[i] + dx * (s - _s[i]) - dz * aside, _z[i] + dz * (s - _s[i]) + dx * aside);
    }
}
