using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// Metro lines as coloured bands bending gently from station to station (lines sharing a tunnel run side by side),
/// the line being drawn, and every train where the simulation has it.
/// </summary>
public partial class MetroRenderer : Node3D
{
    private readonly MeshKit _kit = new();
    private MeshInstance3D _lines = null!;
    private MultiMesh _trains = null!;
    private readonly List<MetroTrainView> _views = new();
    private readonly List<(Vector3 a, Vector3 b, int line, int hop)> _hops = new();
    private readonly Dictionary<(int, int), int> _shared = new();
    /// <summary>How far a line is drawn beyond the edge: as far as its trains go.</summary>
    private const float Beyond = MetroNetwork.OffMapCells / 2f * Grid.CellMeters;
    private bool _edges;
    private int _version = -1, _cityVersion = -1, _pendingVersion = -1, _shownLine = -2;

    /// <summary>The line picked with the inspect tool (-1 none): it is drawn bolder and the others fade.</summary>
    public int SelectedLine = -1;

    public override void _Ready()
    {
        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _lines = new MeshInstance3D { Mesh = new ArrayMesh(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_lines);
        var train = new MeshKit();
        train.Box(new Vector3(-9, 0.2f, -1.5f), new Vector3(9, 3.4f, 1.5f), Colors.White);
        train.Box(new Vector3(-9.1f, 1.6f, -1.55f), new Vector3(9.1f, 2.6f, 1.55f), new Color(0.1f, 0.13f, 0.18f));
        _trains = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = train.ToMesh(new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.4f, EmissionEnabled = true, Emission = new Color(0.12f, 0.12f, 0.12f) }),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _trains, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private static Vector3 Center(Building b) => new((b.Cell.X + b.Size * 0.5f) * Grid.CellMeters, 0.6f, (b.Cell.Y + b.Size * 0.5f) * Grid.CellMeters);

    /// <summary>Call under the sim lock every frame.</summary>
    public void Sync(SimWorld w, IReadOnlyList<Int2> pending, Int2? next, int extending, int pendingVersion, bool drawing, LinkQuote? link, int linkTo, (int Line, int Hop)? pulled)
    {
        if (_edges != drawing || _version != w.Metro.Version || _cityVersion != w.CityVersion || _pendingVersion != pendingVersion || _shownLine != SelectedLine)
        {
            _version = w.Metro.Version;
            _cityVersion = w.CityVersion;
            _pendingVersion = pendingVersion;
            _shownLine = SelectedLine;
            _edges = drawing;
            Rebuild(w, pending, next, extending, link, linkTo, pulled);
        }

        w.SnapshotTrains(_views);
        _trains.InstanceCount = _views.Count;
        for (var i = 0; i < _views.Count; i++)
        {
            var v = _views[i];
            _trains.SetInstanceTransform(i, new Transform3D(new Basis(Vector3.Up, -v.Heading), new Vector3(v.X, 0.7f, v.Z)));
            _trains.SetInstanceColor(i, Palette.MetroLine(v.Color).SrgbToLinear());
        }
    }

    private void Rebuild(SimWorld w, IReadOnlyList<Int2> pending, Int2? nextStop, int extending, LinkQuote? link, int linkTo, (int Line, int Hop)? pulled)
    {
        _hops.Clear();
        _shared.Clear();
        _kit.Clear();
        foreach (var line in w.Metro.Lines)
        {
            var color = Palette.MetroLine(line.Color).SrgbToLinear();
            var bold = line.Id == SelectedLine;
            var faded = SelectedLine >= 0 && !bold;
            var n = line.Stations.Count;
            // a line being drawn on is shown the way it would become
            for (var i = 0; i < (line.Id == extending ? 0 : line.Loop ? n : n - 1); i++)
            {
                int ia = line.Stations[i], ib = line.Stations[(i + 1) % n];
                if (w.Buildings[ia] is null || w.Buildings[ib] is null) continue;
                // lines through the same tunnel sit beside each other, always on the same side whichever way they run
                var key = (Math.Min(ia, ib), Math.Max(ia, ib));
                var lane = _shared.GetValueOrDefault(key);
                _shared[key] = lane + 1;
                var hop = ia < ib ? line.Track[i] : line.Track[i].Back();
                // the hop in hand is shown where it is pulled to
                if (pulled == (line.Id, i)) continue;
                var shift = (lane + 1) / 2 * 3.4f * (lane % 2 == 0 ? 1 : -1);
                Ribbon(hop, shift, 0.6f, bold ? 5.5f : 3.6f, new Color(color, faded ? 0.08f : 0.25f), line.Id, i);
                Ribbon(hop, shift, 0.65f, bold ? 2f : 1.2f, new Color(color, faded ? 0.3f : 0.95f));
            }
            foreach (var id in line.Stations)
                if (w.Buildings[id] is { } st)
                {
                    Dot(Center(st) + Vector3.Up * 0.1f, bold ? 6f : 4.5f, new Color(color, faded ? 0.3f : 0.95f));
                    if (st.Kind != BuildingKind.MetroPortal) continue;
                    var (from, to) = (Center(st), Center(st) + Outward(st.Cell) * Beyond);
                    Band(from, to, bold ? 5.5f : 3.6f, new Color(color, faded ? 0.08f : 0.25f));
                    Band(from + Vector3.Up * 0.05f, to + Vector3.Up * 0.05f, bold ? 2f : 1.2f, new Color(color, faded ? 0.3f : 0.95f));
                }
        }

        // the line being clicked together, in the colour it will get, as far as the stop under the pointer
        var carried = w.Metro.Line(extending);
        var next = Palette.MetroLine(carried?.Color ?? w.Metro.FreeColorOrDefault()).SrgbToLinear();
        var way = new List<(Int2 Cell, bool Portal)>();
        var clicked = new List<Int2>(pending);
        if (nextStop is { } over) clicked.Add(over);
        foreach (var cell in clicked)
        {
            var portal = w.BuildingOn(cell) is { Kind: BuildingKind.MetroPortal } || w.CanPlacePortal(cell);
            if (!portal && w.BuildingOn(cell) is not { Kind: BuildingKind.MetroStation }) continue;
            way.Add((cell, portal));
            Dot(CivicRenderer.Center(cell, 1) + Vector3.Up * 0.8f, 7f, new Color(next, 0.95f));
        }
        if (carried is not null && way.Count > 0)
        {
            var old = new List<(Int2 Cell, bool Portal)>();
            foreach (var id in carried.Stations)
                if (w.Buildings[id] is { } st) old.Add((st.Cell, st.Kind == BuildingKind.MetroPortal));
            if (old[^1].Cell != way[0].Cell) old.Reverse();
            old.AddRange(way.GetRange(1, way.Count - 1));
            way = old;
        }
        var round = way.Count > 3 && way[0].Cell == way[^1].Cell;
        if (round) way.RemoveAt(way.Count - 1);
        foreach (var hop in MetroTrack.Lay(way, round)) Ribbon(hop, 0, 0.8f, 1.6f, new Color(next, 0.95f));
        if (link is { Stops.Count: > 1 }) Planned(w, link.Stops, link.Loop, w.Metro.Line(linkTo));
        foreach (var (near, plan) in link?.Joins ?? []) Planned(w, plan.Stops, plan.Loop, w.Metro.Line(near));
        // where the line may leave the map
        if (_edges)
            for (var k = 0; k < Grid.Size; k++)
                foreach (var cell in new Int2[] { new(k, 0), new(k, Grid.Size - 1), new(0, k), new(Grid.Size - 1, k) })
                {
                    if (!w.CanPlacePortal(cell)) continue;
                    var rim = CivicRenderer.Center(cell, 1) + Outward(cell) * Grid.CellMeters * 0.25f + Vector3.Up * 0.6f;
                    var along = Outward(cell).Cross(Vector3.Up) * Grid.CellMeters * 0.42f;
                    Band(rim - along, rim + along, 4f, new Color(next, 0.55f));
                }
        _kit.ToMesh(null, (ArrayMesh)_lines.Mesh);
    }

    /// <summary>What a station under the pointer would add to its line, dashed.</summary>
    private void Planned(SimWorld w, IReadOnlyList<int> stops, bool loop, MetroLine? line)
    {
        var color = new Color(Palette.MetroLine(line?.Color ?? w.Metro.FreeColorOrDefault()).SrgbToLinear(), 0.95f);
        var had = new HashSet<(int, int)>();
        for (var i = 0; line is not null && i < (line.Loop ? line.Stations.Count : line.Stations.Count - 1); i++)
            had.Add((Cell(line.Stations[i]), Cell(line.Stations[(i + 1) % line.Stations.Count])));
        var way = new List<(Int2 Cell, bool Portal)>();
        foreach (var at in stops) way.Add((Grid.FromIndex(at), w.BuildingOn(Grid.FromIndex(at)) is { Kind: BuildingKind.MetroPortal }));
        var hops = MetroTrack.Lay(way, loop);
        for (var i = 0; i < hops.Length; i++)
            if (!had.Contains((stops[i], stops[(i + 1) % stops.Count]))) Dashes(hops[i], 1.2f, 2.2f, color);

        int Cell(int id) => Grid.Index(w.Buildings[id]!.Cell);
    }

    private void Dashes(MetroHop hop, float y, float half, Color c)
    {
        const float dash = 16, gap = 10;
        for (float s = 0; s < hop.Length; s += dash + gap)
        {
            var (a, b) = (hop.At(s / hop.Length), hop.At(Mathf.Min(1, (s + dash) / hop.Length)));
            Band(new Vector3(a.X, y, a.Y), new Vector3(b.X, y, b.Y), half, c);
        }
    }

    private static Vector3 Outward(Int2 cell)
    {
        var d = Dirs.Offsets[(int)SimWorld.GateSide(Grid.Index(cell))];
        return new Vector3(d.X, 0, d.Y);
    }

    /// <summary>A band along the track; beside its middle line by <paramref name="shift"/>, but back in the middle at the stations.</summary>
    private void Ribbon(MetroHop hop, float shift, float y, float half, Color c, int line = -1, int index = -1)
    {
        const int steps = 24;
        (Vector3 at, Vector3 side) Cut(int k)
        {
            var t = k / (float)steps;
            var (p, way) = (hop.At(t), hop.Direction(t));
            var side = new Vector3(-way.Y, 0, way.X);
            return (new Vector3(p.X, y, p.Y) + side * (shift * Mathf.SmoothStep(0, 1, Mathf.Min(1, 5 * Mathf.Min(t, 1 - t)))), side * half);
        }
        var (a, sa) = Cut(0);
        for (var k = 1; k <= steps; k++)
        {
            var (b, sb) = Cut(k);
            _kit.Quad(a - sa, a + sa, b + sb, b - sb, Vector3.Up, c);
            if (line >= 0) _hops.Add((a, b, line, index));
            (a, sa) = (b, sb);
        }
    }

    private void Band(Vector3 a, Vector3 b, float half, Color c)
    {
        var side = (b - a).Cross(Vector3.Up).Normalized() * half;
        _kit.Quad(a - side, a + side, b + side, b - side, Vector3.Up, c);
    }

    private void Dot(Vector3 p, float r, Color c)
    {
        _kit.Quad(p + new Vector3(-r, 0, 0), p + new Vector3(0, 0, -r), p + new Vector3(r, 0, 0), p + new Vector3(0, 0, r), Vector3.Up, c);
    }

    /// <summary>How near to a line one has to click.</summary>
    private const float Within = Grid.CellMeters * 0.75f;

    private static float Off(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = new Vector2(b.X - a.X, b.Z - a.Z);
        var ap = new Vector2(p.X - a.X, p.Z - a.Z);
        return (ap - ab * Mathf.Clamp(ap.Dot(ab) / Mathf.Max(ab.LengthSquared(), 1), 0, 1)).Length();
    }

    /// <summary>The hop within reach of a point that is nearest to it; of the preferred line, if that runs there.</summary>
    public (int Line, int Hop)? HopAt(Vector3 p, int preferred)
    {
        (int, int)? best = null;
        var least = (true, Within);
        foreach (var (a, b, line, hop) in _hops)
        {
            var off = (line != preferred, Off(p, a, b));
            if (off.Item2 >= Within || off.CompareTo(least) >= 0) continue;
            (least, best) = (off, (line, hop));
        }
        return best;
    }

    /// <summary>The line running within reach of a point; clicking again steps to the next one sharing the spot.</summary>
    public int LineAt(Vector3 p, int after)
    {
        var found = new List<int>();
        foreach (var (a, b, line, _) in _hops)
            if (Off(p, a, b) < Within && !found.Contains(line)) found.Add(line);
        if (found.Count == 0) return -1;
        var at = found.IndexOf(after);
        return found[(at + 1) % found.Count];
    }
}
