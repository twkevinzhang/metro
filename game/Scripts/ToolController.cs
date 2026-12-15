using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public enum Tool { Inspect, Road2, Road4, Road6, OneWay, Bulldoze, ZoneR, ZoneC, ZoneI, Power, Water, Sewage, Dump, Station, MetroLine, BusStop, BusLine, BusLane }

/// <summary>Turns mouse gestures into sim commands, with a ghost preview and a live cost.</summary>
public partial class ToolController : Node3D
{
    public Tool Tool { get; private set; } = Tool.Inspect;
    public event Action<Tool>? ToolChanged;
    public event Action<Int2>? Inspected;
    /// <summary>A gesture was turned into a command (for feedback sounds).</summary>
    public event Action<Tool>? Committed;

    /// <summary>Zone tools paint low density (small buildings only) while this is on.</summary>
    public bool LowDensity { get; private set; }
    public event Action<bool>? DensityChanged;

    public void SetLowDensity(bool low)
    {
        LowDensity = low;
        _lastPreviewEnd = null;
        DensityChanged?.Invoke(low);
    }

    public Int2? Hover { get; private set; }
    public long PreviewCost { get; private set; }
    public bool PreviewAffordable { get; private set; } = true;

    private Main _main = null!;
    private Int2? _dragStart;
    private MultiMesh _ghost = null!;
    private Int2? _lastPreviewEnd;
    private Int2? _lastPreviewStart;
    private Tool _lastPreviewTool;
    private readonly List<Int2> _lineStops = new();

    /// <summary>Stops clicked so far for the bus line being drawn.</summary>
    public IReadOnlyList<Int2> PendingLine => _lineStops;
    public int PendingVersion { get; private set; }

    public override void _Ready()
    {
        _main = GetParent<Main>();
        var box = new MeshKit();
        box.Box(new Vector3(-11.6f, 0, -11.6f), new Vector3(11.6f, 1, 11.6f), Colors.White);
        _ghost = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = box.ToMesh(Shaders.VertexColor(0.5f, unshaded: true, transparent: true)) };
        AddChild(new MultiMeshInstance3D { Multimesh = _ghost, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void SetTool(Tool t)
    {
        Tool = t;
        ClearLine();
        _dragStart = null;
        _lastPreviewEnd = null;
        ToolChanged?.Invoke(t);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } when Tool == Tool.BusLine:
                if (Hover is { } stopAt) ClickLineStop(stopAt);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when Tool == Tool.BusLine:
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                if (Hover is { } h) _dragStart = h;
                if (Tool is Tool.Power or Tool.Water or Tool.Sewage or Tool.Dump or Tool.Station or Tool.OneWay or Tool.BusStop or Tool.Inspect) Commit();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                if (_dragStart is not null) Commit();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: false }:
                if (_main.Rig.RotatedThisDrag) break;
                if (_dragStart is not null) _dragStart = null;
                else if (_lineStops.Count > 0) FinishLine(false);
                else SetTool(Tool.Inspect);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter } when _lineStops.Count > 0:
                FinishLine(false);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                if (_dragStart is not null) _dragStart = null;
                else if (_lineStops.Count > 0) ClearLine();
                else SetTool(Tool.Inspect);
                break;
        }
    }

    private void ClearLine()
    {
        if (_lineStops.Count == 0) return;
        _lineStops.Clear();
        PendingVersion++;
    }

    /// <summary>Add the stop under (or right next to) the cursor to the line; clicking the first stop again closes a loop.</summary>
    private void ClickLineStop(Int2 at)
    {
        Int2? stop = null;
        _main.Host.ReadLocked(w =>
        {
            var best = 2;
            foreach (var cell in w.Buses.Stops.Keys)
            {
                var d = Grid.FromIndex(cell).ManhattanTo(at);
                if (d < best) { best = d; stop = Grid.FromIndex(cell); }
            }
        });
        if (stop is not { } s) return;
        if (_lineStops.Count >= 2 && s == _lineStops[0])
        {
            FinishLine(true);
            return;
        }
        if (_lineStops.Count > 0 && _lineStops[^1] == s) return;
        _lineStops.Add(s);
        PendingVersion++;
    }

    private void FinishLine(bool loop)
    {
        if (_lineStops.Count >= 2)
        {
            _main.Host.Enqueue(new CreateBusLine(_lineStops.ToArray(), loop));
            Committed?.Invoke(Tool.BusLine);
        }
        ClearLine();
    }

    private static Int2 CellAt(Vector3 p) => new((int)Mathf.Floor(p.X / Grid.CellMeters), (int)Mathf.Floor(p.Z / Grid.CellMeters));

    /// <summary>Road drag locks to the dominant axis.</summary>
    private static Int2 RoadEnd(Int2 a, Int2 b) =>
        Math.Abs(b.X - a.X) >= Math.Abs(b.Y - a.Y) ? new Int2(b.X, a.Y) : new Int2(a.X, b.Y);

    /// <summary>
    /// A road drag: one straight run, or, when dragged well off both axes, two runs joined by a bend
    /// (the longer one first). The second run starts one cell past the corner so no cell is quoted twice.
    /// </summary>
    private static void RoadLegs(Int2 a, Int2 h, List<(Int2 a, Int2 b)> legs)
    {
        legs.Clear();
        var corner = RoadEnd(a, h);
        legs.Add((a, corner));
        int dx = h.X - corner.X, dy = h.Y - corner.Y;
        if (Math.Min(Math.Abs(h.X - a.X), Math.Abs(h.Y - a.Y)) < 2) return;
        legs.Add((corner + new Int2(Math.Sign(dx), Math.Sign(dy)), h));
    }

    private readonly List<(Int2 a, Int2 b)> _legs = new();

    private static byte Lanes(Tool t) => t switch { Tool.Road2 => 2, Tool.Road4 => 4, _ => 6 };

    private void Commit()
    {
        if (Hover is not { } h) return;
        var a = _dragStart ?? h;
        _dragStart = null;
        if (Tool is Tool.Road2 or Tool.Road4 or Tool.Road6)
        {
            RoadLegs(a, h, _legs);
            foreach (var (la, lb) in _legs) _main.Host.Enqueue(new PlaceRoad(la, lb, Lanes(Tool)));
            _lastPreviewEnd = null;
            return;
        }
        ISimCommand? cmd = Tool switch
        {
            Tool.Bulldoze => new Bulldoze(a, h),
            Tool.ZoneR => new PaintZone(a, h, ZoneType.Residential, LowDensity),
            Tool.ZoneC => new PaintZone(a, h, ZoneType.Commercial, LowDensity),
            Tool.ZoneI => new PaintZone(a, h, ZoneType.Industrial, LowDensity),
            Tool.Power => new PlaceUtility(h, BuildingKind.PowerPlant),
            Tool.Water => new PlaceUtility(h, BuildingKind.WaterPump),
            Tool.Sewage => new PlaceUtility(h, BuildingKind.SewagePlant),
            Tool.Dump => new PlaceUtility(h, BuildingKind.GarbageDump),
            Tool.OneWay => new ToggleOneWay(h),
            Tool.Station => new PlaceStation(h),
            Tool.MetroLine => new ConnectMetro(a, h),
            Tool.BusStop => new ToggleBusStop(h),
            Tool.BusLane => BusLaneCommand(a, RoadEnd(a, h)),
            _ => null,
        };
        if (cmd is not null)
        {
            _main.Host.Enqueue(cmd);
            Committed?.Invoke(Tool);
        }
        if (Tool == Tool.Inspect) Inspected?.Invoke(h);
        _lastPreviewEnd = null;
    }

    /// <summary>The first cell decides: drag from a plain road to paint, from a bus lane to remove.</summary>
    private PaintBusLane BusLaneCommand(Int2 a, Int2 b)
    {
        var on = true;
        _main.Host.ReadLocked(w => on = !w.Roads.BusLane[Grid.Index(a)]);
        return new PaintBusLane(a, b, on);
    }

    public override void _Process(double delta)
    {
        var mouse = GetViewport().GetMousePosition();
        var hit = _main.Rig.GroundHit(mouse);
        Hover = hit is { } p && Grid.InBounds(CellAt(p)) ? CellAt(p) : null;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (Hover is not { } h || Tool == Tool.Inspect)
        {
            _ghost.InstanceCount = 0;
            PreviewCost = 0;
            return;
        }
        if (_lastPreviewEnd == h && _lastPreviewStart == _dragStart && _lastPreviewTool == Tool) return;
        _lastPreviewEnd = h;
        _lastPreviewStart = _dragStart;
        _lastPreviewTool = Tool;

        var a = _dragStart ?? h;
        var cells = new List<Int2>();
        Color col;
        long cost = 0;
        float height = 0.6f;
        switch (Tool)
        {
            case Tool.Road2 or Tool.Road4 or Tool.Road6:
            {
                RoadLegs(a, h, _legs);
                foreach (var (la, lb) in _legs) Rect(la, lb, cells);
                col = new Color(0.55f, 0.8f, 1f, 0.45f);
                var lanes = Lanes(Tool);
                _main.Host.ReadLocked(w =>
                {
                    foreach (var (la, lb) in _legs) cost += w.QuoteRoad(la, lb, lanes);
                });
                break;
            }
            case Tool.Bulldoze:
                Rect(a, h, cells);
                col = new Color(1f, 0.3f, 0.25f, 0.4f);
                height = 3;
                break;
            case Tool.ZoneR or Tool.ZoneC or Tool.ZoneI:
                Rect(a, h, cells);
                col = Tool == Tool.ZoneR ? Palette.ZoneR : Tool == Tool.ZoneC ? Palette.ZoneC : Palette.ZoneI;
                if (LowDensity) col = col.Lerp(Colors.White, 0.45f);
                col.A = LowDensity ? 0.3f : 0.45f;
                height = LowDensity ? 0.3f : 0.9f;
                break;
            case Tool.Power or Tool.Water or Tool.Sewage or Tool.Dump:
                Rect(h, h + new Int2(1, 1), cells);
                var (kind, tint) = Tool switch
                {
                    Tool.Power => (BuildingKind.PowerPlant, Palette.Power),
                    Tool.Water => (BuildingKind.WaterPump, Palette.Water),
                    Tool.Sewage => (BuildingKind.SewagePlant, Palette.Sewage),
                    _ => (BuildingKind.GarbageDump, Palette.Garbage),
                };
                col = tint;
                col.A = 0.5f;
                height = 10;
                cost = Specs.UtilityCost(kind);
                break;
            case Tool.Station:
                cells.Add(h);
                col = new Color(0.3f, 0.65f, 1f, 0.5f);
                height = 6;
                cost = MetroNetwork.StationCost;
                break;
            case Tool.MetroLine:
                cells.Add(a);
                cells.Add(h);
                col = new Color(0.3f, 0.65f, 1f, 0.5f);
                height = 4;
                if (_dragStart is not null) _main.Host.ReadLocked(w => cost = w.QuoteMetro(a, h));
                break;
            case Tool.BusStop:
                cells.Add(h);
                col = new Color(Palette.Bus, 0.55f);
                height = 3;
                _main.Host.ReadLocked(w => cost = w.Roads.IsRoad(h) && !w.Buses.Stops.ContainsKey(Grid.Index(h)) ? BusNetwork.StopCost : 0);
                break;
            case Tool.BusLane:
            {
                var b = RoadEnd(a, h);
                Rect(a, b, cells);
                col = new Color(0.85f, 0.3f, 0.22f, 0.5f);
                height = 0.5f;
                _main.Host.ReadLocked(w =>
                {
                    if (w.Roads.BusLane[Grid.Index(a)]) return;
                    foreach (var c in cells)
                        if (w.Roads.IsRoad(c) && !w.Roads.BusLane[Grid.Index(c)]) cost += BusNetwork.LaneCostPerCell;
                });
                break;
            }
            case Tool.BusLine:
                cells.Add(h);
                col = new Color(1, 1, 1, 0.3f);
                height = 0.4f;
                break;
            default:
                cells.Add(h);
                col = new Color(1, 1, 1, 0.35f);
                break;
        }
        PreviewCost = cost;
        long money = 0;
        _main.Host.ReadLocked(w => money = w.Budget.Money);
        PreviewAffordable = cost <= money;
        if (!PreviewAffordable) col = new Color(1f, 0.2f, 0.2f, 0.55f);

        _ghost.InstanceCount = cells.Count;
        for (var i = 0; i < cells.Count; i++)
        {
            var c = cells[i];
            var pos = new Vector3((c.X + 0.5f) * Grid.CellMeters, 0, (c.Y + 0.5f) * Grid.CellMeters);
            _ghost.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(new Vector3(1, height, 1)), pos));
            _ghost.SetInstanceColor(i, col);
        }
    }

    private static void Rect(Int2 a, Int2 b, List<Int2> into)
    {
        for (var y = Math.Min(a.Y, b.Y); y <= Math.Max(a.Y, b.Y); y++)
        for (var x = Math.Min(a.X, b.X); x <= Math.Max(a.X, b.X); x++)
            if (Grid.InBounds(new Int2(x, y))) into.Add(new Int2(x, y));
    }
}
