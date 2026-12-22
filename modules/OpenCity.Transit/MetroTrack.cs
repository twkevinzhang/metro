using System.Numerics;

namespace OpenCity.Sim;

/// <summary>The tunnel from one stop to the next, laid like a railway: an arc out of the stop, a straight, and an arc into the next. World metres, X east and Y south.</summary>
public readonly struct MetroHop
{
    public readonly Vector2 From, To;
    public readonly float Length;
    /// <summary>Direction it sets out in, how far each arc turns (signed) and how long the straight is.</summary>
    private readonly float _heading, _first, _last, _radius, _straight;

    private MetroHop(Vector2 from, Vector2 to, float heading, float first, float straight, float last, float radius)
    {
        (From, To, _heading, _first, _straight, _last, _radius) = (from, to, heading, first, straight, last, radius);
        Length = (MathF.Abs(first) + MathF.Abs(last)) * radius + straight;
    }

    private static Vector2 Along(float a) => new(MathF.Cos(a), MathF.Sin(a));
    private static Vector2 Beside(float a) => new(-MathF.Sin(a), MathF.Cos(a));
    private static float Angle(Vector2 v) => MathF.Atan2(v.Y, v.X);

    /// <summary>How far to turn from one direction to another, going round the given way.</summary>
    private static float Turn(float from, float to, int way)
    {
        var a = (to - from) * way % MathF.Tau;
        if (a < 0) a += MathF.Tau;
        return a > MathF.Tau - 1e-3f ? 0 : a * way;
    }

    /// <summary>The shortest track between two stops; a direction left out is free, and the track runs straight there.</summary>
    internal static MetroHop Between(Vector2 from, float? leaving, float? arriving, Vector2 to, float radius)
    {
        var chord = Vector2.Distance(from, to);
        if (leaving is null && arriving is null || chord < 1) return new MetroHop(from, to, Angle(to - from), 0, chord, 0, 0);
        // even a stop left square to the straight way has room for both arcs
        radius = MathF.Min(radius, chord / MetroTrack.ChordPerRadius);
        if (leaving is null) return Between(to, arriving + MathF.PI, null, from, radius).Back();
        MetroHop? best = null;
        foreach (var g in new[] { 1, -1 })
        {
            var start = from + g * radius * Beside(leaving.Value);
            foreach (var e in arriving is null ? new[] { 0 } : [1, -1])
            {
                // the centres of the arcs are joined by the straight and the difference of their sides
                var between = (arriving is { } a ? to + e * radius * Beside(a) : to) - start;
                var across = (e - g) * radius;
                var rest = between.LengthSquared() - across * across;
                if (rest < 0) continue;
                var straight = MathF.Sqrt(rest);
                var way = Angle(between) - MathF.Atan2(across, straight);
                var hop = new MetroHop(from, to, leaving.Value, Turn(leaving.Value, way, g), straight, arriving is { } b ? Turn(way, b, e) : 0, radius);
                if (best is null || hop.Length < best.Value.Length) best = hop;
            }
        }
        return best ?? new MetroHop(from, to, Angle(to - from), 0, chord, 0, 0);
    }

    /// <summary>The same tunnel the other way.</summary>
    public MetroHop Back() => new(To, From, _heading + _first + _last + MathF.PI, -_last, _straight, -_first, _radius);

    /// <summary>The point a fraction of the way along.</summary>
    public Vector2 At(float t)
    {
        var s = Math.Clamp(t, 0, 1) * Length;
        var arc = MathF.Abs(_first) * _radius;
        if (s < arc) return Bend(From, _heading, _first, s);
        var p = Bend(From, _heading, _first, arc);
        s -= arc;
        var way = _heading + _first;
        return s <= _straight ? p + s * Along(way) : Bend(p + _straight * Along(way), way, _last, s - _straight);
    }

    private Vector2 Bend(Vector2 from, float heading, float turn, float run)
    {
        if (turn == 0 || run <= 0) return from;
        var side = MathF.Sign(turn) * _radius;
        return from + side * (Beside(heading) - Beside(heading + run / side));
    }

    /// <summary>The way the track points there (length 1).</summary>
    public Vector2 Direction(float t)
    {
        var s = Math.Clamp(t, 0, 1) * Length;
        var arc = MathF.Abs(_first) * _radius;
        if (s < arc) return Along(_heading + s / _radius * MathF.Sign(_first));
        s -= arc + _straight;
        return Along(_heading + _first + (s > 0 && _radius > 0 ? s / _radius * MathF.Sign(_last) : 0));
    }
}

/// <summary>Lays a line's track through its stops without a corner anywhere.</summary>
public static class MetroTrack
{
    /// <summary>Radius of the bends where the stops leave room for it.</summary>
    public const float Radius = 4 * Grid.CellMeters;
    /// <summary>A bend's radius is at most the distance between the stops divided by this.</summary>
    internal const int ChordPerRadius = 4;

    /// <summary>One hop per pair of neighbours, and one from the last stop to the first on a loop. Portals are crossed square to the edge of the map.</summary>
    public static MetroHop[] Lay(IReadOnlyList<(Int2 Cell, bool Portal)> stops, bool loop)
    {
        var n = stops.Count;
        if (n < 2) return [];
        var at = new Vector2[n];
        for (var i = 0; i < n; i++) at[i] = new Vector2(stops[i].Cell.X + 0.5f, stops[i].Cell.Y + 0.5f) * Grid.CellMeters;
        // half of every turn is made before the stop and half after it; an end may point anywhere
        var heading = new float?[n];
        for (var i = 0; i < n; i++)
            if (loop || i > 0 && i < n - 1) heading[i] = Through(at[(i + n - 1) % n], at[i], at[(i + 1) % n]);
        if (!loop)
        {
            if (stops[0].Portal) heading[0] = Outward(stops[0].Cell) + MathF.PI;
            if (stops[^1].Portal) heading[^1] = Outward(stops[^1].Cell);
        }
        var hops = new MetroHop[loop ? n : n - 1];
        for (var i = 0; i < hops.Length; i++) hops[i] = MetroHop.Between(at[i], heading[i], heading[(i + 1) % n], at[(i + 1) % n], Radius);
        return hops;
    }

    private static float Outward(Int2 cell)
    {
        var d = Dirs.Offsets[(int)Edge.SideOf(Grid.Index(cell))];
        return MathF.Atan2(d.Y, d.X);
    }

    private static float Through(Vector2 before, Vector2 at, Vector2 after)
    {
        Vector2 arriving = at - before, leaving = after - at;
        return MathF.Atan2(arriving.Y, arriving.X) + MathF.Atan2(arriving.X * leaving.Y - arriving.Y * leaving.X, Vector2.Dot(arriving, leaving)) / 2;
    }
}
