using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Bus stops (a shelter on each kerb, with the people waiting) and, on demand, each line's route as a coloured ribbon on the road.</summary>
public partial class BusRenderer : Node3D
{
    private const int MaxFiguresPerStop = 20;

    private MultiMesh _shelters = null!, _people = null!;
    private MeshInstance3D _routes = null!;
    private readonly MeshKit _kit = new();
    private readonly List<(int cell, Vector3 center, bool horizontal, float hw)> _stops = new();
    /// <summary>Where the shelters of each stop stand, on either side of the street: beside a driveway, not in it.</summary>
    private readonly List<(Vector3 One, Vector3 Other)> _places = new();
    private ulong _gates;
    private readonly List<int> _path = new();
    private readonly Dictionary<int, List<int>> _lineCells = new();
    private int _version = -1, _roadVersion = -1, _pendingVersion = -1, _shownLine = -2, _waitingSig = -1;
    private int _shownTerminal = -1;
    private int[] _shownDoors = [];
    private bool _shownRoutes;

    /// <summary>Draw the route ribbons (a bus tool is in hand, or a line is selected).</summary>
    public bool ShowRoutes;
    /// <summary>The coach terminal selected, whose coaches' way is shown; -1 for none.</summary>
    public int Terminal = -1;
    /// <summary>Where the terminal in hand would have its stops, to show the way its coaches would take.</summary>
    public int[] Doors = [];
    public int SelectedLine = -1;

    /// <summary>They look down the road's edge at the traffic: a quarter turn from the way a person's model faces.</summary>
    private static readonly Basis ToTheRoad = new(Vector3.Up, Mathf.Pi / 2);

    private static readonly Color StopRing = Palette.Stop.SrgbToLinear(), MallMark = Palette.ZoneC.SrgbToLinear();

    /// <summary>A stop's shelter. Local frame: the road runs along X, the shelter stands on the +Z kerb facing the road.</summary>
    public static ArrayMesh Shelter()
    {
        var frame = new Color(0.25f, 0.27f, 0.3f);
        var s = new MeshKit();
        s.Box(new Vector3(-2.3f, 0.3f, 0.55f), new Vector3(2.3f, 2.3f, 0.62f), new Color(0.62f, 0.8f, 0.88f));
        s.Box(new Vector3(-2.6f, 2.4f, -0.6f), new Vector3(2.6f, 2.56f, 0.8f), frame);
        foreach (var x in new[] { -2.4f, 2.4f })
            s.Box(new Vector3(x - 0.07f, 0, 0.5f), new Vector3(x + 0.07f, 2.4f, 0.66f), frame);
        s.Box(new Vector3(-1.3f, 0.45f, 0.15f), new Vector3(1.3f, 0.56f, 0.5f), new Color(0.6f, 0.45f, 0.3f));
        s.Box(new Vector3(3.25f, 0, -0.05f), new Vector3(3.35f, 3.1f, 0.05f), frame);
        s.Box(new Vector3(2.95f, 2.45f, -0.07f), new Vector3(3.65f, 3.15f, 0.07f), Palette.Bus);
        return s.ToMesh(Shaders.VertexColor(0.6f));
    }

    /// <summary>On the bus map the stops and the people waiting keep their colours while the city goes pale.</summary>
    public void Keep(bool on)
    {
        foreach (var mm in new[] { _shelters, _people })
            (mm.Mesh.SurfaceGetMaterial(0) as ShaderMaterial)?.SetShaderParameter("clay_keep", on ? 1f : 0f);
    }

    public override void _Ready()
    {
        _shelters = NewMulti(Shelter(), colors: false);

        _people = PedestrianRenderer.Multi(far: false);
        AddChild(new MultiMeshInstance3D { Multimesh = _people });

        _routes = new MeshInstance3D
        {
            Mesh = new ArrayMesh(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            },
        };
        AddChild(_routes);
    }

    private MultiMesh NewMulti(Mesh mesh, bool colors)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = colors, Mesh = mesh };
        AddChild(new MultiMeshInstance3D { Multimesh = mm });
        return mm;
    }

    /// <summary>How high above the ground a line passes, where it does.</summary>
    private readonly Dictionary<int, (float Up, float Aside)> _heights = new();

    private static Vector3 Center(int cell, float y = 0)
    {
        var c = Grid.FromIndex(cell);
        return new Vector3((c.X + 0.5f) * Grid.CellMeters, y, (c.Y + 0.5f) * Grid.CellMeters);
    }

    /// <summary>
    /// The line whose route passes a cell. Repeated clicks cycle: the line after <paramref name="after"/>,
    /// and after the last one -1, so the road underneath can still be inspected.
    /// </summary>
    public int LineAt(int cell, int after)
    {
        var first = -1;
        var takeNext = false;
        foreach (var (id, cells) in _lineCells)
        {
            if (!cells.Contains(cell) && !cells.Contains(RoadNetwork.Deck(cell))) continue;
            if (first < 0) first = id;
            if (takeNext) return id;
            if (id == after) takeNext = true;
        }
        return takeNext ? -1 : first;
    }

    /// <summary>Kerb placement for one side of a stop (side = ±1).</summary>
    private static Transform3D Kerb(Vector3 center, bool horizontal, float hw, int side, Vector3 local)
    {
        var angle = horizontal ? (side > 0 ? 0 : Mathf.Pi) : (side > 0 ? Mathf.Pi / 2 : -Mathf.Pi / 2);
        var basis = new Basis(Vector3.Up, angle);
        var away = horizontal ? new Vector3(0, 0, side) : new Vector3(side, 0, 0);
        return new Transform3D(basis, center + away * (hw + 1.1f) + basis * local);
    }

    /// <summary>Call under the sim lock.</summary>
    public void Sync(SimWorld w, IReadOnlyList<Int2> pending, Int2? nextStop, int pendingVersion, LinkQuote? link, int linkTo)
    {
        var gates = 17UL;
        foreach (var cell in w.Buses.Stops.Keys) gates = gates * 1099511628211UL + Entrances.CodeOf(w, cell);
        var changed = _version != w.Buses.Version || _roadVersion != w.Roads.Version || _gates != gates;
        if (changed)
        {
            _version = w.Buses.Version;
            _roadVersion = w.Roads.Version;
            _gates = gates;
            _stops.Clear();
            _places.Clear();
            foreach (var cell in w.Buses.Stops.Keys)
            {
                if (w.Buses.IsOutside(cell)) continue;
                var horizontal = w.Roads.RunsOnTo(cell, Grid.Neighbor(cell, 0)) || w.Roads.RunsOnTo(cell, Grid.Neighbor(cell, 2));
                _stops.Add((cell, Center(cell), horizontal, w.Roads.Lanes[cell] * 3.5f / 2));
                _places.Add((Center(cell) + Aside(1), Center(cell) + Aside(-1)));

                Vector3 Aside(int side)
                {
                    var along = Entrances.Beside(w, cell, horizontal ? side > 0 ? 1 : 3 : side > 0 ? 0 : 2, horizontal ? 0 : 1, 0, 3.7f);
                    return horizontal ? new Vector3(along, 0, 0) : new Vector3(0, 0, along);
                }
            }
            _shelters.InstanceCount = _stops.Count * 2;
            for (var i = 0; i < _stops.Count; i++)
            {
                var (_, _, horizontal, hw) = _stops[i];
                _shelters.SetInstanceTransform(i * 2, Kerb(_places[i].One, horizontal, hw, 1, Vector3.Zero));
                _shelters.SetInstanceTransform(i * 2 + 1, Kerb(_places[i].Other, horizontal, hw, -1, Vector3.Zero));
            }
            _lineCells.Clear();
            _heights.Clear();
            foreach (var line in w.Buses.Lines)
            {
                w.BusRoutePath(line, _path);
                for (var i = 0; i < _path.Count; i++)
                    if (_path[i] is var node && RoadNetwork.IsDeck(node)) _heights[node] = (w.Roads.HeightOf(node), w.Roads.AsideBy(node));
                _lineCells[line.Id] = new List<int>(_path);
            }
            _waitingSig = -1;
        }

        // people waiting: a few figures on each kerb, in two rows facing the road
        var sig = 17;
        foreach (var (cell, _, _, _) in _stops) sig = sig * 31 + w.Buses.Stops[cell].Waiting;
        if (sig != _waitingSig)
        {
            _waitingSig = sig;
            var total = 0;
            foreach (var (cell, _, _, _) in _stops) total += Mathf.Min(w.Buses.Stops[cell].Waiting, MaxFiguresPerStop);
            _people.InstanceCount = total;
            var n = 0;
            for (var i = 0; i < _stops.Count; i++)
            {
                var (cell, _, horizontal, hw) = _stops[i];
                var count = Mathf.Min(w.Buses.Stops[cell].Waiting, MaxFiguresPerStop);
                for (var k = 0; k < count; k++)
                {
                    var side = k % 2 == 0 ? 1 : -1;
                    var slot = k / 2;
                    var local = new Vector3(-1.9f + slot % 5 * 0.85f + (slot / 5) * 0.3f, 0, -0.35f - slot / 5 * 0.7f);
                    var (coat, size, custom) = PedestrianRenderer.Dress(cell * 7 + k * 13, 0, 0, 1);
                    var at = Kerb(side > 0 ? _places[i].One : _places[i].Other, horizontal, hw, side, local);
                    _people.SetInstanceTransform(n, new Transform3D(at.Basis * ToTheRoad * Basis.FromScale(Vector3.One * size), at.Origin));
                    _people.SetInstanceColor(n, coat);
                    _people.SetInstanceCustomData(n, custom);
                    n++;
                }
            }
        }

        if (!changed && _pendingVersion == pendingVersion && _shownLine == SelectedLine && _shownRoutes == ShowRoutes && _shownTerminal == Terminal && _shownDoors.AsSpan().SequenceEqual(Doors)) return;
        _pendingVersion = pendingVersion;
        _shownLine = SelectedLine;
        _shownRoutes = ShowRoutes;
        (_shownTerminal, _shownDoors) = (Terminal, Doors);
        _kit.Clear();
        if (ShowRoutes)
        {
            foreach (var line in w.Buses.Lines)
            {
                var col = Palette.BusLine3D(line.Color);
                var dim = SelectedLine >= 0 && SelectedLine != line.Id;
                col.A = dim ? 0.25f : 0.92f;
                if (line.Broken) col = new Color(Palette.Bad, col.A);
                Ribbon(_lineCells[line.Id], 0.5f + line.Color % 3 * 1.9f, dim ? 1.0f : 1.7f, col);
            }
            foreach (var (_, center, _, _) in _stops)
            {
                // dark for the pale maps, with a light rim for the asphalt of the city in its own colours
                Ring(center, 5.2f, 6.8f, StopRing);
                Ring(center, 4.7f, 5.2f, new Color(1, 1, 1, 0.9f));
            }
            var next = Palette.BusLine3D(w.Buses.FreeColorOrDefault());
            for (var i = 0; i < pending.Count; i++)
            {
                var c = Center(Grid.Index(pending[i]), 0.2f);
                Ring(c, 0, 5.2f, new Color(next, 0.85f));
                if (i == 0) Ring(c, 6.4f, 7.6f, new Color(next, 0.95f));
            }
            if (pending.Count > 0) Pending(w, pending, nextStop, w.Buses.FreeColorOrDefault());
            if (link is { Stops.Count: > 1 }) Planned(w, link, w.Buses.Line(linkTo));
        }
        foreach (var line in w.Buses.Coaches)
            if (ShowRoutes || line.Terminal == Terminal)
            {
                w.BusRoutePath(line, _path);
                Coaches(w, _path, SelectedLine >= 0);
            }
        if (Doors.Length > 0)
        {
            Coaches(w, w.CoachPath(Doors), false);
            Walk(w, Doors);
        }
        else if (w.Buses.CoachesOf(Terminal) is { Stops.Count: > 0 } own) Walk(w, own.Doors);
        _kit.ToMesh(null, (ArrayMesh)_routes.Mesh);
    }

    /// <summary>The way of a terminal's coaches, edged in white to stand out from the lines of the city.</summary>
    private void Coaches(SimWorld w, List<int> cells, bool dim)
    {
        foreach (var node in cells)
            if (node >= 0 && RoadNetwork.IsDeck(node)) _heights[node] = (w.Roads.HeightOf(node), w.Roads.AsideBy(node));
        var alpha = dim ? 0.25f : 1;
        Ribbon(cells, 0.4f, 3f, new Color(1, 1, 1, alpha));
        Ribbon(cells, 0.9f, 2f, new Color(Palette.BusLine3D(BusNetwork.CoachColor), alpha), 0.03f);
    }

    /// <summary>The land within a walk of the stops of a coach terminal, edged, and the malls people from outside get to by it.</summary>
    private void Walk(SimWorld w, int[] stops)
    {
        const float half = Grid.CellMeters / 2f, wide = 1.6f;
        var col = Palette.BusLine3D(BusNetwork.CoachColor);
        Int2[] at = Array.ConvertAll(stops, Grid.FromIndex);
        var near = new HashSet<Int2>();
        foreach (var stop in at)
            for (var y = -BusNetwork.WalkRadiusCells; y <= BusNetwork.WalkRadiusCells; y++)
            for (var x = -BusNetwork.WalkRadiusCells; x <= BusNetwork.WalkRadiusCells; x++)
                if (Math.Abs(x) + Math.Abs(y) <= BusNetwork.WalkRadiusCells && Grid.InBounds(stop + new Int2(x, y))) near.Add(stop + new Int2(x, y));
        foreach (var cell in near)
        {
            var c = Center(Grid.Index(cell), 0.1f);
            _kit.Quad(c + new Vector3(-half, 0, -half), c + new Vector3(half, 0, -half), c + new Vector3(half, 0, half), c + new Vector3(-half, 0, half), Vector3.Up, new Color(col, 0.22f));
            foreach (var o in Dirs.Offsets)
            {
                if (Array.Exists(at, stop => (cell + o).ManhattanTo(stop) <= BusNetwork.WalkRadiusCells)) continue;
                var way = new Vector3(o.X, 0, o.Y);
                var side = new Vector3(-way.Z, 0, way.X) * half;
                var edge = c + way * (half - wide / 2) + Vector3.Up * 0.04f;
                Strip(edge - side, edge + side, wide, new Color(col, 0.95f));
            }
        }
        foreach (var mall in w.MallsByCoachStop(stops)) Mark(mall);
    }

    /// <summary>Lights up the lot of a mall, and a frame around it that shows past the walls.</summary>
    private void Mark(Building mall)
    {
        const float wide = 2.4f;
        var from = new Vector3(mall.Cell.X * Grid.CellMeters, 0.2f, mall.Cell.Y * Grid.CellMeters);
        var side = mall.Size * Grid.CellMeters;
        Vector3 b = from + new Vector3(side, 0, 0), c = from + new Vector3(side, 0, side), d = from + new Vector3(0, 0, side);
        _kit.Quad(from, b, c, d, Vector3.Up, new Color(MallMark, 0.45f));
        foreach (var (p, q) in new[] { (from, b), (b, c), (c, d), (d, from) }) Strip(p + Vector3.Up * 0.05f, q + Vector3.Up * 0.05f, wide, MallMark);
    }

    /// <summary>The way the buses would drive if the line being drawn were finished at the stop under the pointer.</summary>
    private void Pending(SimWorld w, IReadOnlyList<Int2> stops, Int2? next, int color)
    {
        var all = new List<Int2>(stops);
        var loop = next is { } n && all.Count > 1 && n == all[0];
        if (!loop && next is { } on && on != all[^1])
        {
            all.Add(on);
            Ring(Center(Grid.Index(on), 0.2f), 0, 5.2f, new Color(Palette.BusLine3D(color), 0.45f));
        }
        if (all.Count < 2) return;
        var cells = w.BusRouteThrough(all, loop);
        foreach (var node in cells)
            if (node >= 0 && RoadNetwork.IsDeck(node)) _heights[node] = (w.Roads.HeightOf(node), w.Roads.AsideBy(node));
        Ribbon(cells, 0.5f + color % 3 * 1.9f, 1.7f, new Color(Palette.BusLine3D(color), 0.92f));
        // no road leads on to the next stop: that is where the line breaks off
        for (var i = 0; i < cells.Count; i++)
            if (cells[i] < 0 && cells[(i + 1) % cells.Count] is var to && cells[i - 1] != to)
                Strip(Center(cells[i - 1], 0.25f), Center(to, 0.25f), 0.9f, new Color(Palette.Bad, 0.9f));
    }

    /// <summary>The way buses would drive to a stop under the pointer and on from it, dashed.</summary>
    private void Planned(SimWorld w, LinkQuote link, BusLine? line)
    {
        var col = new Color(Palette.BusLine3D(line?.Color ?? w.Buses.FreeColorOrDefault()), 0.95f);
        var had = new HashSet<int>(line is null ? [] : _lineCells[line.Id]);
        w.LinkPath(link, _path);
        for (var i = 1; i < _path.Count; i++)
        {
            int a = _path[i - 1], b = _path[i];
            if (a < 0 || b < 0 || had.Contains(a) && had.Contains(b)) continue;
            Vector3 pa = Center(a, 0.16f + w.Roads.HeightOf(a)), pb = Center(b, 0.16f + w.Roads.HeightOf(b));
            Strip(pa.Lerp(pb, 0.2f), pa.Lerp(pb, 0.8f), 2.6f, col);
        }
        foreach (var at in link.Stops)
            if (!(line?.Stops.Contains(at) ?? false)) Ring(Center(at, 0.2f), 0, 5.2f, col);
    }

    /// <summary>A band along consecutive cells, shifted to the right of travel so both directions of a line show side by side.</summary>
    private void Ribbon(List<int> cells, float offset, float width, Color col, float up = 0)
    {
        for (var i = 1; i < cells.Count; i++)
        {
            int a = cells[i - 1], b = cells[i];
            if (a < 0 || b < 0) continue;
            var (from, to) = (_heights.GetValueOrDefault(a), _heights.GetValueOrDefault(b));
            Vector3 pa = Center(a, 0.11f + up + from.Up), pb = Center(b, 0.11f + up + to.Up);
            var dir = (pb - pa).Normalized();
            var right = new Vector3(-dir.Z, 0, dir.X).Normalized();
            // overlap a little so corners close up
            Strip(pa + right * (Math.Max(offset, from.Aside) + width / 2) - dir * offset, pb + right * (Math.Max(offset, to.Aside) + width / 2) + dir * offset, width, col);
        }
    }

    private void Strip(Vector3 a, Vector3 b, float width, Color col)
    {
        var dir = (b - a).Normalized();
        var side = new Vector3(-dir.Z, 0, dir.X).Normalized() * (width / 2);
        _kit.Quad(a - side, a + side, b + side, b - side, Vector3.Up, col);
    }

    private void Ring(Vector3 c, float r0, float r1, Color col)
    {
        c.Y = Mathf.Max(c.Y, 0.13f);
        const int n = 20;
        for (var i = 0; i < n; i++)
        {
            float a0 = Mathf.Tau * i / n, a1 = Mathf.Tau * (i + 1) / n;
            var p0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0));
            var p1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            _kit.Quad(c + p0 * r0, c + p1 * r0, c + p1 * r1, c + p0 * r1, Vector3.Up, col);
        }
    }
}
