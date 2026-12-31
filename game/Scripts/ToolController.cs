using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public enum Tool { Inspect, Road2, Road4, Road6, Ramp, OneWay, Diamond, Trumpet, Cloverleaf, Bulldoze, ZoneR, ZoneC, IndM, IndL, IndE, IndH, Power, Water, Sewage, Dump, Station, MetroLine, BusStop, BusLine, BusLane, School1, School2, University, ParkS, ParkL, Police, Fire, Clinic, Playground, Sports, Amusement, Move, BusDepot, CopyZones, Roundabout, Event, SmallRoundabout, LargeRoundabout, Crosswalk, Arterial, CoachTerminal, CarPark, ParkingGarage, Walkway, Footbridge, ServicePoint, CentralPark, ConventionCenter, OwnHighway, TakeMetro, NightMarket, WholesaleMarket, FreightStation, Airport }

/// <summary>Turns mouse gestures into sim commands, with a ghost preview and a live cost.</summary>
public partial class ToolController : Node3D
{
    public Tool Tool { get; private set; } = Tool.Inspect;
    public event Action<Tool>? ToolChanged;
    public event Action<Int2>? Inspected;
    /// <summary>A gesture was turned into a command (for feedback sounds).</summary>
    public event Action<Tool>? Committed;

    /// <summary>The shop tool sets land aside for corner shops while this is on, else for malls.</summary>
    public bool LowDensity { get; private set; }
    public event Action<bool>? DensityChanged;

    public void SetLowDensity(bool low)
    {
        LowDensity = low;
        _lastPreviewEnd = null;
        DensityChanged?.Invoke(low);
    }

    /// <summary>Road tools build elevated roads while this is on, and ramps lead down from them; else ramps lead up.</summary>
    public bool Raised { get; private set; }

    public void SetRaised(bool raised)
    {
        Raised = raised;
        _dragStart = null;
        _lastPreviewEnd = null;
    }

    /// <summary>Which of the two cards for the tool in hand it is: corner shops, or the one that has to do with the elevated road.</summary>
    public bool Variant => Tool == Tool.ZoneC ? LowDensity : (IsRoad(Tool) || Tool == Tool.Ramp) && Raised;

    /// <summary>The tools that lay roads, on either level.</summary>
    public static bool IsRoad(Tool t) => t is Tool.Road2 or Tool.Road4 or Tool.Road6 or Tool.OneWay;

    /// <summary>The building a tool places with one click, if it is that kind of tool.</summary>
    public static BuildingKind? Placed(Tool t) => t switch
    {
        Tool.Power => BuildingKind.PowerPlant,
        Tool.Water => BuildingKind.WaterPump,
        Tool.Sewage => BuildingKind.SewagePlant,
        Tool.Dump => BuildingKind.GarbageDump,
        Tool.BusDepot => BuildingKind.BusDepot,
        Tool.CoachTerminal => BuildingKind.CoachTerminal,
        Tool.CarPark => BuildingKind.CarPark,
        Tool.ParkingGarage => BuildingKind.ParkingGarage,
        Tool.ServicePoint => BuildingKind.ServicePoint,
        Tool.Station => BuildingKind.MetroStation,
        Tool.School1 => BuildingKind.ElementarySchool,
        Tool.School2 => BuildingKind.HighSchool,
        Tool.University => BuildingKind.University,
        Tool.ParkS => BuildingKind.SmallPark,
        Tool.ParkL => BuildingKind.LargePark,
        Tool.Police => BuildingKind.PoliceStation,
        Tool.Fire => BuildingKind.FireStation,
        Tool.Clinic => BuildingKind.Clinic,
        Tool.Playground => BuildingKind.Playground,
        Tool.Sports => BuildingKind.SportsPark,
        Tool.Amusement => BuildingKind.AmusementPark,
        Tool.CentralPark => BuildingKind.CentralPark,
        Tool.ConventionCenter => BuildingKind.ConventionCenter,
        Tool.NightMarket => BuildingKind.NightMarket,
        Tool.WholesaleMarket => BuildingKind.WholesaleMarket,
        Tool.FreightStation => BuildingKind.FreightStation,
        Tool.Airport => BuildingKind.Airport,
        _ => null,
    };

    /// <summary>How far (in cells from the lot's edge) a building's effect reaches; 0 when it has no radius.</summary>
    public static int Reach(BuildingKind k) => k switch
    {
        BuildingKind.ElementarySchool => Specs.ElementaryRadius,
        BuildingKind.HighSchool => Specs.HighSchoolRadius,
        // its students come from the whole city, so the whole map lights up
        BuildingKind.University => Grid.Size * 3 / 2,
        // it goes by blocks, not as the crow flies: the preview lights up the cells
        BuildingKind.CentralPark or BuildingKind.Airport => 0,
        var park when Specs.IsPark(park) => Specs.ParkRadius(park),
        BuildingKind.PoliceStation or BuildingKind.FireStation or BuildingKind.Clinic => Specs.ServiceRadius,
        // what counts is who walks there and who lacks spaces, and that has its own colours
        BuildingKind.CarPark or BuildingKind.ParkingGarage => 0,
        _ => CivicSpecs.IsDirty(k) ? CivicSpecs.DirtRadius : 0,
    };

    public Int2? Hover { get; private set; }
    public long PreviewCost { get; private set; }
    public bool PreviewAffordable { get; private set; } = true;
    /// <summary>What keeps the thing in hand from being built under the mouse.</summary>
    public Obstacle PreviewWhy { get; private set; }
    /// <summary>The road cells where the coach terminal in hand would have its stops.</summary>
    public int[] CoachDoors { get; private set; } = [];
    /// <summary>Where the car park in hand is held, and the road cell it would open onto; null without one, and where it cannot stand.</summary>
    public (Int2 At, int Door)? CarParkInHand { get; private set; }
    /// <summary>How many junctions would get priority, 0 where it is taken away.</summary>
    public int PreviewJunctions { get; private set; }
    /// <summary>Whether the interchange under the pointer joins an elevated road.</summary>
    public bool PreviewAloft { get; private set; }

    /// <summary>Whether some of the land being zoned is left out for lying beside the highway without a street.</summary>
    public bool PreviewSkipsVerge { get; private set; }
    /// <summary>How many buildings no car would get to any more, and how many of them no service point reaches.</summary>
    public int PreviewOnFoot { get; private set; }
    public int PreviewUnserved { get; private set; }
    /// <summary>How many apartments the landmark in hand would let grow to the last level; null without one that does, and where it cannot stand.</summary>
    public int? PreviewLifted { get; private set; }
    /// <summary>Game minutes from outside to the convention center in hand; null without one, and where it cannot stand.</summary>
    public float? PreviewMinutes { get; private set; }
    /// <summary>People a night at the night market in hand; null without one, and where it cannot stand.</summary>
    public int? PreviewGuests { get; private set; }
    /// <summary>Malls the lorries of the wholesale market in hand would get to, and the game minutes there; null without one, and where it cannot stand.</summary>
    public (int Count, float Minutes)? PreviewMalls { get; private set; }
    /// <summary>The same for the logistics parks that could use the freight station in hand, and how many would, the highway being further for them.</summary>
    public (int Count, float Minutes, int Sooner)? PreviewParks { get; private set; }
    /// <summary>People a day who would fly in to shop at the airport in hand, and the apartments it would make unhealthy; null without one, and where it cannot stand.</summary>
    public (int Guests, int Homes)? PreviewFlights { get; private set; }
    /// <summary>The buildings that make way for the thing in hand, by the key of their name; the most frequent first.</summary>
    public IReadOnlyList<(string Name, int Count)> PreviewGone { get; private set; } = [];
    /// <summary>The name of the building it may not take the place of, when that is <see cref="PreviewWhy"/>.</summary>
    public string? PreviewInWay { get; private set; }
    /// <summary>What the bulldozer is kept to: the field whose map is open, or null for everything.</summary>
    private Scope? Only => Domains.ScopeOf(_main.Domains.Current);

    /// <summary>Placed buildings that cost at least this much are not bulldozed without asking.</summary>
    public const int DearFrom = 5_000;
    private Main _main = null!;
    /// <summary>World rectangle (x, z) around all the bulldozer is about to clear, or that would be undone; the cells of the global <c>spot_map</c> in it glow.</summary>
    public Rect2? Spot { get; private set; }
    private readonly byte[] _spotCells = new byte[Grid.CellCount];
    private ImageTexture _spotMap = null!;
    private Domain _lastDomain;
    private Int2? _dragStart;
    private MultiMesh _ghost = null!;
    private MeshInstance3D _model = null!, _reach = null!, _arrow = null!;
    private ShaderMaterial _modelMat = null!, _reachMat = null!;
    private int _lastCityVersion = -1;
    private Int2? _lastPreviewEnd;
    private Int2? _lastPreviewStart;
    private Tool _lastPreviewTool;
    private readonly List<Int2> _lineStops = new();

    /// <summary>Stops clicked so far for the bus line being drawn.</summary>
    private static readonly Int2[] NoStops = [];
    /// <summary>Bus stops clicked so far for a new bus line.</summary>
    public IReadOnlyList<Int2> PendingLine => Tool == Tool.BusLine ? _lineStops : NoStops;
    /// <summary>Station cells clicked so far for a new metro line.</summary>
    public IReadOnlyList<Int2> PendingMetro => Tool == Tool.MetroLine ? _lineStops : NoStops;
    public int PendingVersion { get; private set; }
    /// <summary>The stop under the pointer that the metro or bus line being drawn would go on to.</summary>
    public Int2? NextStop { get; private set; }
    /// <summary>The metro line being drawn on from one of its ends, or -1 for a new one.</summary>
    public int Extending { get; private set; } = -1;

    public override void _Ready()
    {
        _main = GetParent<Main>();
        _spotMap = ImageTexture.CreateFromImage(Image.CreateFromData(Grid.Size, Grid.Size, false, Image.Format.R8, _spotCells));
        RenderingServer.GlobalShaderParameterSet("spot_map", _spotMap.GetRid());
        var box = new MeshKit();
        box.Box(new Vector3(-11.6f, 0, -11.6f), new Vector3(11.6f, 1, 11.6f), Colors.White);
        _ghost = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = box.ToMesh(Shaders.VertexColor(0.5f, unshaded: true, transparent: true)) };
        AddChild(new MultiMeshInstance3D { Multimesh = _ghost, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _modelMat = Shaders.Make(Fx.Ghost);
        _model = new MeshInstance3D { MaterialOverride = _modelMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(_model);
        // which way a ramp is driven: along +x, seen through whatever stands in front
        var arrow = new MeshKit();
        arrow.FlatRect(-26, -2.6f, 10, 2.6f, 0, Colors.White);
        arrow.Tri(new Vector3(10, 0, -8), new Vector3(26, 0, 0), new Vector3(10, 0, 8), Vector3.Up, Colors.White);
        var seen = new StandardMaterial3D { AlbedoColor = Colors.White, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = 10 };
        _arrow = new MeshInstance3D { Mesh = arrow.ToMesh(seen), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(_arrow);
        _reachMat = Shaders.Make(Fx.Reach);
        _reach = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(2, 2), Material = _reachMat },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_reach);
    }

    /// <summary>The domain map that goes with what is in hand or being looked at.</summary>
    public Domain Browsing { get; private set; }

    /// <summary>The tray of choices is open, whether or not one of them is in hand.</summary>
    public bool Choosing { get; private set; }

    /// <summary>
    /// Takes a tool in hand and opens its map; a tool without one works on whatever map is open.
    /// <see cref="Tool.Inspect"/> closes everything.
    /// </summary>
    public void SetTool(Tool t)
    {
        var d = Domains.Of(t);
        Take(t, t != Tool.Inspect && d == Domain.None ? _main.Domains.Current : d, d != Domain.None);
    }

    /// <summary>Opens a tray and its map to look around in, with nothing in hand.</summary>
    public void Browse(Domain d) => Take(Tool.Inspect, d, true);

    /// <summary>Closes the tray and puts the tool down, but stays on the map.</summary>
    public void PutAway() => Take(Tool.Inspect, _main.Domains.Current, false);

    /// <summary>One step back: from a tool to looking around its map, from there to the plain city.</summary>
    public void PutDown()
    {
        if (Tool == Tool.Inspect) SetTool(Tool.Inspect);
        else Take(Tool.Inspect, _main.Domains.Current, Choosing);
    }

    /// <summary>The building being carried to a new place, while <see cref="Tool.Move"/> is in hand.</summary>
    private int _moving = -1;

    /// <summary>Picks a hand-placed building up; the next click puts it down, and the open map stays.</summary>
    public void StartMove(int id)
    {
        _moving = id;
        Take(Tool.Move, _main.Domains.Current, false);
    }

    /// <summary>Zoning picked up with <see cref="Tool.CopyZones"/>, offsets from its top-left corner; null while the area is still being chosen.</summary>
    private List<ZoneCell>? _copied;
    internal bool HoldingZones => _copied is not null;

    /// <summary>Where the copied zoning goes when the pointer is at <paramref name="h"/>: centred on it.</summary>
    private Int2 PasteAt(Int2 h)
    {
        int w = 0, d = 0;
        foreach (var z in _copied!) (w, d) = (Math.Max(w, z.Offset.X), Math.Max(d, z.Offset.Y));
        return new Int2(h.X - w / 2, h.Y - d / 2);
    }

    /// <summary>A quarter turn clockwise.</summary>
    internal void TurnCopied()
    {
        if (_copied is null) return;
        var depth = 0;
        foreach (var z in _copied) depth = Math.Max(depth, z.Offset.Y);
        for (var i = 0; i < _copied.Count; i++)
        {
            var z = _copied[i];
            _copied[i] = z with { Offset = new Int2(depth - z.Offset.Y, z.Offset.X) };
        }
        _lastPreviewEnd = null;
    }

    private void Take(Tool t, Domain d, bool choosing)
    {
        _copied = null;
        Tool = t;
        Browsing = d;
        Choosing = choosing;
        ClearLine();
        _dragStart = null;
        _lastPreviewEnd = null;
        Draft.Take(WayOf(t));
        ToolChanged?.Invoke(t);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        // a question on screen wants its answer first, and so does which city to play; fingers come in by TouchInput
        if (_main.Asking || _main.Covered || TouchMode.On) return;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } when Tool is Tool.BusLine or Tool.MetroLine:
                if (Hover is not { } stopAt) break;
                ClickLineStop(stopAt);
                if (Tool == Tool.MetroLine && _lineStops.Count == 0) Hold(stopAt);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when Tool is Tool.BusLine or Tool.MetroLine:
                CommitPull();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                if (Hover is { } h) _dragStart = h;
                if (Placed(Tool) is not null || Shape(Tool) is not null || Circle(Tool) is not null || Tool is Tool.Ramp or Tool.BusStop or Tool.Crosswalk or Tool.Footbridge or Tool.Inspect or Tool.Move or Tool.Event) Commit();
                // the click has picked the line that is taken hold of
                if (Tool == Tool.Inspect && Hover is { } taken) Hold(taken);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                if (CommitPull()) break;
                if (_dragStart is not null) Commit();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: false }:
                if (_main.Rig.RotatedThisDrag) break;
                if (_held is not null) LetGo();
                else if (_dragStart is not null) _dragStart = null;
                else if (_lineStops.Count > 0) FinishLine(false);
                else PutDown();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter } when _lineStops.Count > 0:
                FinishLine(false);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.R, Echo: false } when Tool == Tool.CopyZones:
                TurnCopied();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.R, Echo: false } when Tool == Tool.Ramp:
                TurnRamp();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.R, Echo: false } when Shape(Tool) is not null:
                TurnInterchange();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                if (_held is not null) LetGo();
                else if (_dragStart is not null) _dragStart = null;
                else if (_lineStops.Count > 0) ClearLine();
                else PutDown();
                break;
        }
    }

    private void ClearLine()
    {
        LetGo();
        Extending = -1;
        _linkFrom = _putDown = _joined = null;
        SetLink(null);
        if (_lineStops.Count == 0) return;
        _lineStops.Clear();
        PendingVersion++;
    }

    /// <summary>The bus stop at a cell or right next to it.</summary>
    private static Int2? BusStopNear(SimWorld w, Int2 at)
    {
        Int2? stop = null;
        var best = 2;
        foreach (var cell in w.Buses.Stops.Keys)
        {
            if (w.Buses.IsOutside(cell)) continue;
            var d = Grid.FromIndex(cell).ManhattanTo(at);
            if (d < best) { best = d; stop = Grid.FromIndex(cell); }
        }
        return stop;
    }

    /// <summary>Add the stop under (or right next to) the cursor to the line; clicking the first stop again closes a loop.</summary>
    private void ClickLineStop(Int2 at)
    {
        Int2? stop = null;
        bool ends = false, ended = false;
        var metro = Tool == Tool.MetroLine;
        _main.Host.ReadLocked(w =>
        {
            if (metro)
            {
                var old = w.BuildingOn(at);
                var outside = old is { Kind: BuildingKind.MetroPortal } || w.CanPlacePortal(at);
                if (old is { Kind: BuildingKind.MetroStation } || outside) stop = at;
                // outside is where a line starts or ends: it needs a station in the city first, and goes no further
                var started = _lineStops.Count > 0;
                ended = _lineStops.Count > 1 && w.BuildingOn(_lineStops[^1]) is not { Kind: BuildingKind.MetroStation };
                var away = started && (w.BuildingOn(_lineStops[0]) is null or { Kind: not BuildingKind.MetroStation });
                if (outside && away && _lineStops.Count == 1) stop = null;
                ends = outside && started && stop is not null;
                return;
            }
            stop = BusStopNear(w, at);
        });
        if (stop is not { } s) return;
        if (metro && ExtendTo(s, ended)) return;
        if (_lineStops.Count >= 2 && s == _lineStops[0])
        {
            if (ends) return;
            FinishLine(true);
            return;
        }
        // the way out was chosen but not paid for: this click takes its place
        if (ended) _lineStops.RemoveAt(_lineStops.Count - 1);
        if (_lineStops.Count > 0 && _lineStops[^1] == s) return;
        _lineStops.Add(s);
        PendingVersion++;
        if (ends) FinishLine(false);
    }

    /// <summary>
    /// A line begun at the end of another one carries that one on. Clicking the same station again takes the next line
    /// that ends there, and after the last a new line. True when the click was dealt with.
    /// </summary>
    private bool ExtendTo(Int2 s, bool ended)
    {
        if (_lineStops.Count == 0 || _lineStops.Count == 1 && _lineStops[0] == s)
        {
            var ends = new List<int>();
            var full = false;
            _main.Host.ReadLocked(w => (ends, full) = (w.LinesEndingAt(s), w.Metro.Lines.Count >= MetroNetwork.MaxLines));
            if (ends.Count == 0) return false;
            var next = _lineStops.Count == 0 ? 0 : ends.IndexOf(Extending) + 1;
            Extending = next < ends.Count ? ends[next] : full ? ends[0] : -1;
            if (_lineStops.Count == 0) _lineStops.Add(s);
            PendingVersion++;
            return true;
        }
        if (Extending < 0) return false;
        bool fits = false, closes = false, replaces = ended;
        var way = new List<Int2>(_lineStops);
        _main.Host.ReadLocked(w =>
        {
            // the end was reached but not paid for: this click takes its place
            replaces |= way.Count > 1 && w.LinesEndingAt(way[^1]).Contains(Extending);
            if (replaces) way.RemoveAt(way.Count - 1);
            way.Add(s);
            fits = w.QuoteMetroExtension(Extending, way.ToArray()) is not null;
            closes = w.LinesEndingAt(s).Contains(Extending) || w.BuildingOn(s) is not { Kind: BuildingKind.MetroStation };
        });
        if (!fits) return true;
        _lineStops.Clear();
        _lineStops.AddRange(way);
        PendingVersion++;
        if (closes) FinishLine(false);
        return true;
    }

    private void FinishLine(bool loop)
    {
        if (_lineStops.Count >= 2 && Tool == Tool.MetroLine && AskMetroLine(_lineStops.ToArray(), loop)) return;
        if (_lineStops.Count >= 2)
        {
            _main.Host.Enqueue(Tool == Tool.MetroLine ? new CreateMetroLine(_lineStops.ToArray(), loop) : new CreateBusLine(_lineStops.ToArray(), loop));
            Committed?.Invoke(Tool);
        }
        ClearLine();
    }

    /// <summary>Asks how to pay for the line; what was drawn stays until the answer is yes. False when the line cannot be built at all.</summary>
    private bool AskMetroLine(Int2[] stations, bool loop)
    {
        MetroQuote? quote = null;
        var line = Extending;
        _main.Host.ReadLocked(w =>
        {
            if (line >= 0)
            {
                if (w.QuoteMetroExtension(line, stations) is { } works) quote = new MetroQuote("pay.extend", works.Cost, works.Daily, works.BreakEven);
            }
            else if (w.Metro.Lines.Count < MetroNetwork.MaxLines && w.QuoteMetroLine(stations, loop) is var cost and > 0)
                quote = new MetroQuote("pay.line", cost, w.QuoteMetroLineDaily(stations, loop), w.QuoteMetroLineBreakEven(stations, loop));
        });
        if (quote is null) return false;
        void Build(bool bond)
        {
            _main.Host.Enqueue(line >= 0 ? new ExtendMetroLine(line, stations, bond) : new CreateMetroLine(stations, loop, bond));
            // stations built from here on go on the line extended last
            if (line >= 0) _linkTo[0] = line;
            Committed?.Invoke(Tool.MetroLine);
            ClearLine();
        }
        // through tunnels that are there already it costs nothing, so there is nothing to ask
        if (quote.Cost == 0) Build(false);
        else _main.AskPay(quote, Build);
        return true;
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

    /// <summary>The industry a tool lays out land for, or None.</summary>
    public static IndustryKind Kind(Tool t) => t switch
    {
        Tool.IndM => IndustryKind.Manufacturing,
        Tool.IndL => IndustryKind.Logistics,
        Tool.IndE => IndustryKind.Electronics,
        Tool.IndH => IndustryKind.Headquarters,
        _ => IndustryKind.None,
    };

    /// <summary>The kind of interchange a tool builds, or null.</summary>
    public static InterchangeKind? Shape(Tool t) => t switch
    {
        Tool.Diamond => InterchangeKind.Diamond,
        Tool.Trumpet => InterchangeKind.Trumpet,
        Tool.Cloverleaf => InterchangeKind.Cloverleaf,
        Tool.Roundabout => InterchangeKind.Roundabout,
        _ => null,
    };

    /// <summary>The size of roundabout a tool builds, or null.</summary>
    public static RoundaboutSize? Circle(Tool t) => t switch
    {
        Tool.SmallRoundabout => RoundaboutSize.Small,
        Tool.LargeRoundabout => RoundaboutSize.Large,
        _ => null,
    };

    /// <summary>Whether an interchange lifts the road that runs east–west over the other, not the one that runs north–south.</summary>
    public bool Across { get; private set; }

    /// <summary>The junction that a click at a cell is about.</summary>
    private Int2 JunctionNear(Int2 h, InterchangeKind kind)
    {
        _main.Host.ReadLocked(w => h = w.JunctionNear(h, kind, Across) ?? h);
        return h;
    }

    private Int2 CrossingNear(Int2 h, RoundaboutSize size)
    {
        _main.Host.ReadLocked(w => h = w.RoundaboutCentre(h, size));
        return h;
    }

    private static byte Lanes(Tool t) => t switch { Tool.Road2 => 2, Tool.Road4 => 4, _ => 6 };

    private void Commit()
    {
        if (Hover is not { } h) return;
        var a = _dragStart ?? h;
        _dragStart = null;
        if (Tool == Tool.Move)
        {
            CommitMove(h);
            return;
        }
        // an event is held at a place that stands already
        if (Tool == Tool.Event) return;
        if (Links(Tool))
        {
            CommitLink(h);
            return;
        }
        if (Tool == Tool.CopyZones)
        {
            // the first drag picks the zoning up, every click after it lays a copy down
            if (_copied is null)
            {
                List<ZoneCell> got = [];
                _main.Host.ReadLocked(w => got = w.CopyZones(a, h));
                if (got.Count > 0) _copied = got;
            }
            else
            {
                _main.Host.Enqueue(new PasteZones(PasteAt(h), _copied.ToArray()));
                Committed?.Invoke(Tool);
            }
            _lastPreviewEnd = null;
            return;
        }
        if (IsRoad(Tool))
        {
            RoadLegs(a, h, _legs);
            _main.Host.Enqueue(new Together([.. _legs.Select(l => (ISimCommand)(Tool == Tool.OneWay ? new PlaceOneWay(l.Item1, l.Item2, Raised) : Raised ? new PlaceDeck(l.Item1, l.Item2, Lanes(Tool)) : new PlaceRoad(l.Item1, l.Item2, Lanes(Tool))))]));
            _lastPreviewEnd = null;
            return;
        }
        if (Tool == Tool.OwnHighway)
        {
            CommitHighway(a, h);
            return;
        }
        if (Tool == Tool.Walkway)
        {
            RoadLegs(a, h, _legs);
            _main.Host.Enqueue(new Together([.. _legs.Select(l => (ISimCommand)new PlaceWalkway(l.Item1, l.Item2))]));
            _lastPreviewEnd = null;
            return;
        }
        ISimCommand? cmd = Placed(Tool) is { } placed ? (placed == BuildingKind.MetroStation ? new PlaceStation(h) : new PlaceUtility(h, placed)) : Tool switch
        {
            Tool.Bulldoze => new Bulldoze(a, h, Only),
            Tool.ZoneR => new PaintZone(a, h, ZoneType.Residential, false),
            Tool.ZoneC => new PaintZone(a, h, ZoneType.Commercial, LowDensity),
            _ when Kind(Tool) is var kind and not IndustryKind.None => new PaintIndustry(a, h, kind),
            Tool.Ramp when RampAt(h) is { } ramp => new PlaceRamp(ramp.Start, ramp.Way, ramp.Down),
            _ when Shape(Tool) is { } shape => new PlaceInterchange(JunctionNear(h, shape), shape, Across),
            _ when Circle(Tool) is { } size => new PlaceRoundabout(CrossingNear(h, size), size),
            Tool.BusStop => new ToggleBusStop(h),
            Tool.Crosswalk => new ToggleCrosswalk(h),
            Tool.Footbridge => new ToggleFootbridge(h),
            Tool.BusLane => BusLaneCommand(a, RoadEnd(a, h)),
            Tool.Arterial => new SetArterial(a, RoadEnd(a, h)),
            _ => null,
        };
        if (cmd is PlaceStation)
        {
            var free = false;
            _main.Host.ReadLocked(w => free = w.CanPlaceStation(h));
            if (free)
            {
                cmd = null;
                _main.AskPay(new MetroQuote("pay.station", MetroNetwork.StationCost, MetroNetwork.StationUpkeep), bond =>
                {
                    _main.Host.Enqueue(new PlaceStation(h, bond));
                    Committed?.Invoke(Tool.Station);
                });
            }
        }
        if (cmd is PlaceUtility { Kind: var landmark } && Specs.IsSignature(landmark))
        {
            var ready = false;
            _main.Host.ReadLocked(w => ready = w.MayChoose(Specs.StageOf(landmark)) && w.CanPlace(h, landmark) && w.Budget.Money >= Specs.UtilityCost(landmark));
            if (ready)
            {
                // there is no way back from this one
                var build = cmd;
                cmd = null;
                var both = Specs.LandmarksOf(Specs.StageOf(landmark));
                var other = both[0] == landmark ? both[1] : both[0];
                _main.Ask($"ask.{landmark}", $"${Specs.UtilityCost(landmark):#,0}\n{string.Format(L10n.T("ask.signature.d"), L10n.T(other.ToString()))}", () =>
                {
                    _main.Host.Enqueue(build);
                    Committed?.Invoke(Tool);
                    SetTool(Tool.Inspect);
                }, $"ask.{landmark}.yes", "ask.signature.no");
            }
        }
        if (cmd is Bulldoze)
        {
            // tearing down something dear is asked about first
            var worth = 0;
            var names = new List<string>();
            _main.Host.ReadLocked(w =>
            {
                var gone = w.Doomed(a, h, Only, byHand: true);
                foreach (var id in gone.Buildings)
                    if (w.Buildings[id] is { } b && b.Kind != BuildingKind.Zoned && Specs.UtilityCost(b.Kind) >= DearFrom)
                    {
                        worth += Specs.UtilityCost(b.Kind);
                        names.Add(L10n.T(b.Kind.ToString()));
                    }
                foreach (var it in gone.Interchanges)
                {
                    worth += Specs.InterchangeCost(it.Kind, it.Aloft);
                    names.Add(L10n.T(it.Kind.ToString()));
                }
                foreach (var r in gone.Roundabouts)
                {
                    if (Specs.RoundaboutCost(r.Size) < DearFrom) continue;
                    worth += Specs.RoundaboutCost(r.Size);
                    names.Add(L10n.T(r.Size == RoundaboutSize.Large ? nameof(Tool.LargeRoundabout) : nameof(Tool.SmallRoundabout)));
                }
            });
            if (worth > 0)
            {
                var (tool, tear) = (Tool, cmd);
                var list = names.Count > 3 ? string.Join("、", names.GetRange(0, 3)) + "…" : string.Join("、", names);
                _main.Ask("ask.bulldoze", $"{list}\n{string.Format(L10n.T("ask.bulldoze.d"), worth.ToString("#,0"))}", () =>
                {
                    _main.Host.Enqueue(tear);
                    Committed?.Invoke(tool);
                });
                cmd = null;
            }
        }
        if (cmd is not null)
        {
            _main.Host.Enqueue(cmd);
            Committed?.Invoke(Tool);
        }
        if (Tool == Tool.Inspect) Inspected?.Invoke(h);
        _lastPreviewEnd = null;
    }

    /// <summary>Shows the arrow half way between two cells.</summary>
    private void Point(Int2 a, Int2 b, Dir4 way, float height)
    {
        _arrow.Transform = new Transform3D(new Basis(Vector3.Up, -(int)way * Mathf.Pi / 2), new Vector3((a.X + b.X + 1) * Grid.CellMeters / 2f, height, (a.Y + b.Y + 1) * Grid.CellMeters / 2f));
        _arrow.Visible = true;
    }

    /// <summary>The ramp for the road under the pointer; null where there is none.</summary>
    private Ramp? RampAt(Int2 h)
    {
        Ramp? ramp = null;
        _main.Host.ReadLocked(w => ramp = w.RampOver(h, Turned, Raised));
        return ramp;
    }

    /// <summary>Ramps are driven the other way: west or north.</summary>
    public bool Turned { get; private set; }

    public void TurnRamp()
    {
        Turned = !Turned;
        _lastPreviewEnd = null;
    }

    /// <summary>The other of the two roads is lifted over the crossing.</summary>
    public void TurnInterchange()
    {
        Across = !Across;
        _lastPreviewEnd = null;
    }

    /// <summary>The cell under the pointer on the level the tool works on; what lies on top is hit first by those that work on both.</summary>
    /// <summary>The cells the preview covers.</summary>
    private List<Int2> _laid = [];

    private Int2? CellUnder(Vector2 mouse)
    {
        Int2? On(float height) => _main.Rig.GroundHit(mouse, height) is { } p && Grid.InBounds(CellAt(p)) ? CellAt(p) : null;
        if (IsRoad(Tool)) return On(Raised ? Interchange.DeckHeight : 0);
        // among anything but roads the bulldozer reaches for what stands on the ground
        if (Tool is not (Tool.Ramp or Tool.Bulldoze or Tool.Inspect) || Tool == Tool.Bulldoze && Only is { Roads: false } || On(Interchange.DeckHeight) is not { } above) return On(0);
        var hit = false;
        _main.Host.ReadLocked(w => hit = w.Roads.IsCovered(Grid.Index(above)));
        return hit ? above : On(0);
    }

    /// <summary>Puts the carried building down, after asking how to pay when it is a station. A place it cannot stand on keeps it in hand.</summary>
    private void CommitMove(Int2 to)
    {
        var id = _moving;
        MetroQuote? quote = null;
        var ready = false;
        _main.Host.ReadLocked(w =>
        {
            if (!w.CanMove(id, to)) return;
            var cost = w.QuoteMove(id, to);
            if (w.Buildings[id]!.Kind == BuildingKind.MetroStation) quote = new MetroQuote("pay.move", cost, w.QuoteMoveDaily(id, to), InCash: true);
            else ready = cost <= w.Budget.Money;
        });
        void Put(bool bond)
        {
            _main.Host.Enqueue(new MoveBuilding(id, to, bond));
            Committed?.Invoke(Tool.Move);
            PutDown();
            _main.Select(to);
        }
        if (quote is not null) _main.AskPay(quote, Put);
        else if (ready) Put(false);
        // refused: the city says why, and nothing is spent
        else _main.Host.Enqueue(new MoveBuilding(id, to));
    }

    /// <summary>The first cell decides: drag from a plain road to paint, from a bus lane to remove.</summary>
    private PaintBusLane BusLaneCommand(Int2 a, Int2 b)
    {
        var on = true;
        _main.Host.ReadLocked(w => on = !w.Roads.BusLane[Grid.Index(a)]);
        return new PaintBusLane(a, b, on);
    }

    /// <summary>Colours the land a building reaches: green when it does good there, red when it harms.</summary>
    private void ShowReach(Vector3 centre, float metres, bool good)
    {
        var tint = (good ? Domains.Lifts : Domains.Spoils).SrgbToLinear();
        _reachMat.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
        _reachMat.SetShaderParameter("radius_m", metres);
        _reach.Transform = new Transform3D(Basis.Identity.Scaled(new Vector3(metres, 1, metres)), centre + new Vector3(0, 0.35f, 0));
        _reach.Visible = true;
        RenderingServer.GlobalShaderParameterSet("reach_at", new Vector4(centre.X, centre.Z, metres, 1));
        RenderingServer.GlobalShaderParameterSet("reach_tint", new Vector4(tint.R, tint.G, tint.B, 1));
    }

    internal bool ReachShown => _reach.Visible;
    internal int UnservedShown => _unserved.Count;
    /// <summary>Homes the corner shop in hand would be the first to serve.</summary>
    private readonly List<Int2> _unserved = [];
    private static readonly Color Unserved = new(1f, 0.85f, 0.2f, 0.85f);

    private void HideReach()
    {
        if (!_reach.Visible) return;
        _reach.Visible = false;
        RenderingServer.GlobalShaderParameterSet("reach_at", Vector4.Zero);
    }

    /// <summary>Where development checks hold the pointer, so that they leave the real one alone.</summary>
    internal Vector2? Held;
    internal Vector2 Pointer => Held ?? GetViewport().GetMousePosition();

    public override void _Process(double delta)
    {
        // what the hand would do is out of the way while it is shown what would be undone
        if (TouchMode.On) Follow();
        else Hover = ShowsUndo ? null : CellUnder(Pointer);
        UpdatePreview();
        LightUndo();
        if (_unbuilt is not { } due || !_model.Visible || (_rested += delta) < 0.12) return;
        _model.Mesh = Models.Build(due.Kind, due.Faces);
        _unbuilt = null;
    }

    /// <summary>
    /// The model in hand with the doors it would have here, when it has not been drawn before: that takes long enough to notice, so
    /// it waits until the mouse rests and the plain model goes along until then.
    /// </summary>
    private (BuildingKind Kind, Face[] Faces)? _unbuilt;
    private double _rested;

    private void UpdatePreview()
    {
        if (Tool != Tool.Bulldoze || Hover is null) Spot = null;
        var (doors, spaces) = (CoachDoors, CarParkInHand);
        (CoachDoors, CarParkInHand) = ([], null);
        if (PreviewPull()) return;
        if ((Tool is not (Tool.MetroLine or Tool.BusLine) || Hover is null) && NextStop is not null)
        {
            NextStop = null;
            PendingVersion++;
        }
        (PreviewDaily, PreviewLoose) = (0, false);
        if (Hover is null || !Links(Tool)) SetLink(null);
        if (Hover is not { } h || Tool == Tool.Inspect)
        {
            _ghost.InstanceCount = 0;
            _model.Visible = _arrow.Visible = false;
            HideReach();
            PreviewCost = 0;
            PreviewJunctions = 0;
            (PreviewLifted, PreviewMinutes, PreviewGuests, PreviewMalls, PreviewParks, PreviewFlights) = (null, null, null, null, null, null);
            PreviewWhy = Obstacle.None;
            PreviewGone = [];
            PreviewInWay = null;
            _lastPreviewEnd = null;
            return;
        }
        var carried = BuildingKind.Zoned;
        if (Tool == Tool.Move)
        {
            _main.Host.ReadLocked(w => carried = _moving >= 0 && _moving < w.Buildings.Count && w.Buildings[_moving] is { } m ? m.Kind : BuildingKind.Zoned);
            if (carried == BuildingKind.Zoned)
            {
                // gone in the meantime: there is nothing left to carry
                PutDown();
                return;
            }
        }
        if (Placed(Tool) is not null || Tool == Tool.Move || Shape(Tool) is not null || Circle(Tool) is not null || IsRoad(Tool) || Tool is Tool.ZoneR or Tool.ZoneC or Tool.IndM or Tool.IndL or Tool.IndE or Tool.IndH or Tool.CopyZones or Tool.Ramp or Tool.Bulldoze or Tool.BusStop or Tool.Crosswalk or Tool.Arterial or Tool.Walkway or Tool.Footbridge or Tool.OwnHighway)
        {
            // whether a lot is free changes as the city does, not only as the mouse moves
            var version = 0;
            _main.Host.ReadLocked(w => version = w.CityVersion);
            if (version != _lastCityVersion) _lastPreviewEnd = null;
            _lastCityVersion = version;
        }
        if (_asked is not null && !_main.Asking) (_asked, _lastPreviewEnd) = (null, null);
        if (_lastDomain != _main.Domains.Current) _lastPreviewEnd = null;
        _lastDomain = _main.Domains.Current;
        if (_lastPreviewEnd == h && _lastPreviewStart == _dragStart && _lastPreviewTool == Tool)
        {
            (CoachDoors, CarParkInHand) = (doors, spaces);
            return;
        }
        _model.Visible = _arrow.Visible = false;
        _unbuilt = null;
        HideReach();
        _lastPreviewEnd = h;
        _lastPreviewStart = _dragStart;
        _lastPreviewTool = Tool;

        _unserved.Clear();
        var a = _dragStart ?? h;
        var cells = new List<Int2>();
        Color col;
        long cost = 0;
        float height = 0.6f;
        List<Color>? tints = null;
        // how far above the ground each of them is shown
        Func<Int2, float>? lift = null;
        float[]? lifts = null;
        // those from here on stand up round a building, to be seen among the others
        var walls = int.MaxValue;
        var blocked = false;
        PreviewWhy = Obstacle.None;
        PreviewSkipsVerge = false;
        PreviewOnFoot = PreviewUnserved = 0;
        PreviewAloft = false;
        PreviewJunctions = 0;
        (PreviewLifted, PreviewMinutes, PreviewGuests, PreviewMalls, PreviewParks, PreviewFlights) = (null, null, null, null, null, null);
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
                    foreach (var (la, lb) in _legs) cost += Raised ? w.QuoteDeck(la, lb, lanes) : w.QuoteRoad(la, lb, lanes);
                    PreviewWhy = _legs.Select(l => Raised ? w.WhyNoDeck(l.Item1, l.Item2, lanes) : w.WhyNoRoad(l.Item1, l.Item2, lanes)).FirstOrDefault(o => o != Obstacle.None);
                    if (!Raised)
                    {
                        blocked = PreviewWhy != Obstacle.None;
                        return;
                    }
                    // all of it stays unbuilt if ramps are in its way
                    var fits = _legs.TrueForAll(l => w.CanPlaceDeck(l.Item1, l.Item2, lanes));
                    tints = cells.ConvertAll(c => w.CanPlaceDeck(c) && (fits || !w.Roads.IsBeside(Grid.Index(c))) ? new Color(0.55f, 0.8f, 1f, 0.6f) : new Color(1f, 0.2f, 0.2f, 0.7f));
                });
                if (Raised) lift = _ => Interchange.DeckHeight;
                break;
            }
            case Tool.Ramp:
            {
                if (RampAt(h) is not { } ramp)
                {
                    cells.Add(h);
                    col = Colors.White;
                    PreviewWhy = Obstacle.NoRoad;
                    blocked = true;
                    break;
                }
                IReadOnlyList<Int2> missing = [];
                _main.Host.ReadLocked(w =>
                {
                    PreviewWhy = w.WhyNoRamp(ramp);
                    if (PreviewWhy != Obstacle.None) return;
                    (cost, missing) = (w.QuoteRamp(ramp), w.MissingDeck(ramp));
                });
                col = PreviewWhy == Obstacle.None ? new Color(0.4f, 1f, 0.5f, 0.6f) : new Color(1f, 0.2f, 0.2f, 0.6f);
                foreach (var c in ramp.Cells.Prepend(ramp.Start).Append(ramp.End)) if (Grid.InBounds(c) && !cells.Contains(c)) cells.Add(c);
                tints = cells.ConvertAll(_ => col);
                // the cells the deck is carried on over, in the colour of an elevated road
                var laid = cells.Count;
                foreach (var c in missing)
                {
                    cells.Add(c);
                    tints.Add(new Color(0.55f, 0.8f, 1f, 0.6f));
                }
                lifts = cells.Select((c, i) => i >= laid ? Interchange.DeckHeight : ramp.Height((c.X + 0.5f) * Grid.CellMeters, (c.Y + 0.5f) * Grid.CellMeters)).ToArray();
                Int2 first = ramp.Cell(0), last = ramp.Cell(Ramp.Length - 1);
                var over = false;
                _main.Host.ReadLocked(w => over = ramp.Cells.Any(c => Grid.InBounds(c) && w.Roads.IsCovered(Grid.Index(c))));
                Point(first, last, ramp.Way, over ? Interchange.DeckHeight + 1 : Interchange.DeckHeight / 2 + 1);
                break;
            }
            case Tool.Diamond or Tool.Trumpet or Tool.Cloverleaf or Tool.Roundabout:
            {
                // every junction that could become one lights up; the one under the pointer shows the ground it takes and its ramps
                var shape = Shape(Tool)!.Value;
                col = Colors.White;
                tints = [];
                var heights = new List<float>();
                _main.Host.ReadLocked(w =>
                {
                    var here = w.JunctionNear(h, shape, Across);
                    if (here is { } centre)
                    {
                        PreviewWhy = w.WhyNoInterchange(centre, shape, Across);
                        var fits = PreviewWhy == Obstacle.None;
                        var it = w.InterchangeFor(centre, shape, Across);
                        var ramps = it.Ramps().Select(r => r.Cell).ToHashSet();
                        var climbs = it.Slopes().ToDictionary(s => s.Cell, s => s.Height((s.Cell.X + 0.5f) * Grid.CellMeters, (s.Cell.Y + 0.5f) * Grid.CellMeters));
                        PreviewAloft = it.Aloft != Aloft.None;
                        // the road that is off the ground: the elevated one as far as the ramps, or the one that is lifted
                        bool Over(Int2 c) => it.Aloft == Aloft.Short ? it.IsBelow(c) && it.Out(c) >= it.Street.West && it.Out(c) <= it.Street.East
                            : it.IsAbove(c) && (it.Aloft == Aloft.Long || Math.Abs(it.Up(c)) < it.Raised);
                        col = fits ? new Color(0.4f, 1f, 0.5f) : new Color(1f, 0.2f, 0.2f);
                        Rect(it.Low, it.High, cells);
                        // the ramps stand out, and the road that is lifted, as far as it is off the ground
                        foreach (var c in cells) tints.Add(new Color(col, ramps.Contains(c) ? 0.8f : Over(c) ? 0.6f : 0.3f));
                        heights.AddRange(cells.Select(c => climbs.TryGetValue(c, out var up) ? up : PreviewAloft && Over(c) ? Interchange.DeckHeight : 0));
                        if (fits) cost = w.QuoteInterchange(centre, shape, Across);
                    }
                    else
                    {
                        // anywhere else it says why: they only take the place of lights on the highway
                        PreviewWhy = w.WhyNoInterchange(h, shape, Across);
                        cells.Add(h);
                        tints.Add(new Color(1f, 0.2f, 0.2f, 0.55f));
                        heights.Add(0);
                    }
                    foreach (var site in w.InterchangeSites(shape, Across))
                    {
                        if (site == here) continue;
                        cells.Add(site);
                        tints.Add(new Color(0.55f, 0.8f, 1f, 0.75f));
                        heights.Add(w.Roads.IsCovered(Grid.Index(site)) ? Interchange.DeckHeight : 0);
                    }
                });
                lifts = [.. heights];
                break;
            }
            case Tool.SmallRoundabout or Tool.LargeRoundabout:
            {
                var size = Circle(Tool)!.Value;
                col = Colors.White;
                tints = [];
                _main.Host.ReadLocked(w =>
                {
                    var centre = w.RoundaboutCentre(h, size);
                    PreviewWhy = w.WhyNoRoundabout(centre, size);
                    var fits = PreviewWhy == Obstacle.None;
                    // away from any crossing only the cell itself, not ground that nothing would take
                    cells.AddRange(PreviewWhy == Obstacle.NoLights ? [h] : new Roundabout(centre, size).Cells.Where(Grid.InBounds));
                    tints.AddRange(cells.Select(_ => fits ? new Color(0.4f, 1f, 0.5f, 0.6f) : new Color(1f, 0.2f, 0.2f, 0.55f)));
                    if (fits) cost = w.QuoteRoundabout(centre, size);
                    foreach (var site in w.RoundaboutSites(size))
                    {
                        if (site == centre) continue;
                        cells.Add(site);
                        tints.Add(new Color(0.55f, 0.8f, 1f, 0.75f));
                    }
                });
                break;
            }
            case Tool.OwnHighway:
                PreviewHighway(a, h, cells, tints = [], out cost);
                blocked = PreviewWhy != Obstacle.None;
                col = new Color(0.4f, 1f, 0.5f, 0.6f);
                height = 0.6f;
                break;
            case Tool.Bulldoze:
            {
                Rect(a, h, cells);
                col = new Color(1f, 0.3f, 0.25f, 0.4f);
                height = 3;
                // everything that would go lights up whole, and nothing else: a building counts with its full lot
                HashSet<Int2> gone = [], above = [];
                _main.Host.ReadLocked(w =>
                {
                    gone = w.Doomed(a, h, Only, byHand: true).Cells;
                    if (gone.Count == 0 && a == h && Only is null or { Buses: true }) PreviewWhy = w.WhyBusStopStays(h);
                    if (Only is null or { Roads: true }) above = cells.Where(c => w.Roads.IsCovered(Grid.Index(c)) || w.Roads.IsBeside(Grid.Index(c))).ToHashSet();
                });
                lift = c => above.Contains(c) ? Interchange.DeckHeight : 0;
                tints = cells.ConvertAll(c => gone.Contains(c) ? col : new Color(1, 1, 1, 0.12f));
                LightUp(gone);
                break;
            }
            case Tool.IndM or Tool.IndL or Tool.IndE or Tool.IndH:
            {
                Rect(a, h, cells);
                var kind = Kind(Tool);
                col = new Color(Palette.Industry(kind), 0.5f);
                if (_main.Domains.ClayOn) col = new Color(col.Darkened(0.2f), 0.8f);
                height = 0.9f;
                _main.Host.ReadLocked(w => cost = w.QuoteIndustry(a, h, kind));
                (tints, blocked) = Refused(cells, col);
                break;
            }
            case Tool.ZoneR or Tool.ZoneC:
                Rect(a, h, cells);
                col = Tool == Tool.ZoneR ? Palette.ZoneR : Palette.ZoneC;
                var corner = Tool == Tool.ZoneC && LowDensity;
                if (corner) col = col.Lerp(Colors.White, 0.45f);
                col.A = corner ? 0.3f : 0.45f;
                // on a pale domain map a faint tile disappears
                if (_main.Domains.ClayOn) col = new Color(col.Darkened(corner ? 0.1f : 0.25f), corner ? 0.6f : 0.8f);
                height = corner ? 0.3f : 0.9f;
                if (corner)
                {
                    ShowReach(new Vector3((h.X + 0.5f) * Grid.CellMeters, 0, (h.Y + 0.5f) * Grid.CellMeters), (CommerceSpecs.CornerShopRadius + 0.5f) * Grid.CellMeters, true);
                    _main.Host.ReadLocked(w => w.HomesWithoutShop(h, _unserved));
                }
                (tints, blocked) = Refused(cells, col);
                break;
            case var _ when (Tool == Tool.Move ? carried : Placed(Tool)) is { } kind:
            {
                // the building itself, see-through, turned the way it would be built
                var size = Specs.Size(kind);
                Rect(h, h + new Int2(size - 1, size - 1), cells);
                var free = true;
                var access = -1;
                var joins = -1;
                Face[]? faces = null;
                cost = Specs.UtilityCost(kind);
                _main.Host.ReadLocked(w =>
                {
                    if (Tool == Tool.Move) (free, cost) = (w.CanMove(_moving, h), w.QuoteMove(_moving, h));
                    else free = w.CanPlace(h, kind);
                    if (!free && !(Tool == Tool.Move && w.BuildingOn(h) is { } here && here.Id == _moving && here.Cell == h)) PreviewWhy = w.WhyNoLot(h, kind, Tool == Tool.Move ? _moving : -1);
                    access = w.AccessFor(h, kind, Tool == Tool.Move ? _moving : -1);
                    if (access >= 0) faces = Faces.Of(w.Roads, h, kind, w.DoorsAt(h, kind));
                    if (kind == BuildingKind.CoachTerminal && PreviewWhy == Obstacle.None) CoachDoors = [.. w.DoorsAt(h, kind).Where(d => d.Cars).Select(d => d.Cell)];
                    if (Specs.IsCarPark(kind) && PreviewWhy == Obstacle.None && access >= 0) CarParkInHand = (h, access);
                    if (kind == BuildingKind.MetroStation && w.MetroLinesUnder(h) is { Count: > 0 } under) joins = w.Metro.Line(under[0])!.Color;
                });
                blocked = !free;
                if (Tool == Tool.Station && Links(Tool))
                {
                    _main.Host.ReadLocked(w => joins = Preview(w, h, ref cost, w.Metro.Line(LinkTo)?.Color ?? w.Metro.FreeColorOrDefault()));
                    blocked = PreviewWhy != Obstacle.None;
                }
                if (kind == BuildingKind.ServicePoint)
                    // the walkways its handcarts get to
                    _main.Host.ReadLocked(w =>
                    {
                        tints = cells.ConvertAll(_ => new Color(0.5f, 0.85f, 1f, 0.3f));
                        foreach (var c in w.ServiceReachFrom(h).Keys)
                        {
                            cells.Add(Grid.FromIndex(c));
                            tints.Add(new Color(0.3f, 0.95f, 0.45f, 0.65f));
                        }
                    });
                if (kind is BuildingKind.CentralPark or BuildingKind.NightMarket && !blocked)
                    // how far it reaches, and the apartments that would grow for it
                    _main.Host.ReadLocked(w =>
                    {
                        tints = cells.ConvertAll(_ => new Color(0.5f, 0.85f, 1f, 0.3f));
                        var park = kind == BuildingKind.CentralPark;
                        var reach = park ? CivicSpecs.CentralParkRadius : LandSpecs.BustleRadius;
                        for (var y = h.Y - reach; y < h.Y + size + reach; y++)
                        for (var x = h.X - reach; x < h.X + size + reach; x++)
                        {
                            var c = new Int2(x, y);
                            if (!Grid.InBounds(c) || !(park ? CivicSpecs.ParkCovers(kind, h, size, c) : Bustle.Reaches(h, size, c)) || x >= h.X && x < h.X + size && y >= h.Y && y < h.Y + size) continue;
                            cells.Add(c);
                            tints.Add(new Color(0.35f, 0.95f, 0.45f, 0.22f));
                        }
                        walls = cells.Count;
                        var lifted = park ? w.LiftedByPark(h) : w.LiftedByNightMarket(h);
                        if (!park) PreviewGuests = w.NightGuestsAt(h);
                        foreach (var b in lifted) Rect(b.Cell, b.Cell + new Int2(b.Size - 1, b.Size - 1), cells);
                        while (tints.Count < cells.Count) tints.Add(new Color(0.25f, 1f, 0.4f, 0.75f));
                        PreviewLifted = lifted.Count;
                    });
                if (kind == BuildingKind.ConventionCenter && !blocked) _main.Host.ReadLocked(w => PreviewMinutes = w.FairMinutesAt(h));
                if (kind == BuildingKind.FreightStation && !blocked) _main.Host.ReadLocked(w => PreviewParks = w.StationReach(h));
                if (kind == BuildingKind.Airport && !blocked)
                    // where nobody would want to live, and who does
                    _main.Host.ReadLocked(w =>
                    {
                        tints = cells.ConvertAll(_ => new Color(0.5f, 0.85f, 1f, 0.3f));
                        const int reach = CivicSpecs.DirtRadius;
                        for (var y = h.Y - reach; y < h.Y + size + reach; y++)
                        for (var x = h.X - reach; x < h.X + size + reach; x++)
                        {
                            var c = new Int2(x, y);
                            if (!Grid.InBounds(c) || !OpenCity.Sim.Reach.Beside(h, size, c, reach) || x >= h.X && x < h.X + size && y >= h.Y && y < h.Y + size) continue;
                            cells.Add(c);
                            tints.Add(new Color(1f, 0.55f, 0.2f, 0.25f));
                        }
                        walls = cells.Count;
                        var ill = w.DirtiedByAirport(h);
                        foreach (var b in ill) Rect(b.Cell, b.Cell + new Int2(b.Size - 1, b.Size - 1), cells);
                        while (tints.Count < cells.Count) tints.Add(new Color(1f, 0.3f, 0.15f, 0.7f));
                        PreviewFlights = (w.FlightGuestsAt(h), ill.Count);
                    });
                if (kind == BuildingKind.WholesaleMarket && !blocked) _main.Host.ReadLocked(w => PreviewMalls = w.WholesaleReach(h));
                // a station on a track wears the colour of the line it becomes a stop of
                col = joins >= 0 ? new Color(Palette.MetroLine(joins), 0.85f) : new Color(0.5f, 0.85f, 1f, 0.3f);
                height = kind is BuildingKind.ServicePoint or BuildingKind.CentralPark or BuildingKind.NightMarket or BuildingKind.Airport ? 0.4f : 0.15f;
                var centre = CivicRenderer.Center(h, size);
                var drawn = Models.Has(kind, faces);
                _model.Mesh = Models.Build(kind, drawn ? faces : null);
                if (!drawn && faces is not null) (_unbuilt, _rested) = ((kind, faces), 0);
                _model.Transform = new Transform3D(new Basis(Vector3.Up, CivicRenderer.Facing(h, size, access)), centre);
                _model.Visible = true;
                if (Reach(kind) is var reach and > 0)
                    ShowReach(centre, (reach + size / 2f) * Grid.CellMeters, !CivicSpecs.IsDirty(kind));
                break;
            }
            case Tool.MetroLine:
                cells.Add(h);
                col = new Color(0.3f, 0.65f, 1f, 0.5f);
                height = 4;
                // what the line would cost if it went on to the station under the pointer
                _main.Host.ReadLocked(w =>
                {
                    var stops = new List<Int2>(_lineStops);
                    var portal = w.CanPlacePortal(h);
                    if ((portal || w.BuildingOn(h) is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal }) && (stops.Count == 0 || stops[^1] != h)) stops.Add(h);
                    if (portal)
                    {
                        _model.Mesh = Models.Build(BuildingKind.MetroPortal);
                        _model.Transform = new Transform3D(new Basis(Vector3.Up, CivicRenderer.FacingOut(h)), CivicRenderer.Center(h, 1));
                        _model.Visible = true;
                        height = 0.15f;
                    }
                    var ends = stops.Count == 1 && _lineStops.Count == 0 ? w.LinesEndingAt(h) : [];
                    var works = Extending >= 0 && stops.Count >= 2 ? w.QuoteMetroExtension(Extending, stops.ToArray()) : null;
                    cost = stops.Count < 2 ? 0 : Extending >= 0 ? (int)(works?.Cost ?? 0) : (int)w.QuoteMetroLine(stops.ToArray(), false);
                    // the pointer wears the colour of the line it is about to carry on
                    if (w.Metro.Line(Extending >= 0 ? Extending : ends.Count > 0 ? ends[0] : -1) is { } on) col = new Color(Palette.MetroLine(on.Color), 0.6f);
                    Int2? next = _lineStops.Count > 0 && stops.Count > _lineStops.Count && (Extending >= 0 ? works is not null : w.QuoteMetroLine(stops.ToArray(), false) > 0) ? h : null;
                    if (next == NextStop) return;
                    NextStop = next;
                    PendingVersion++;
                });
                _lastPreviewEnd = null;
                break;
            case Tool.BusStop:
                cells.Add(h);
                col = new Color(Palette.Bus, 0.55f);
                height = 3;
                _main.Host.ReadLocked(w =>
                {
                    if (Links(Tool))
                    {
                        col = new Color(Palette.BusLine(Preview(w, h, ref cost, w.Buses.Line(LinkTo)?.Color ?? w.Buses.FreeColorOrDefault())), 0.8f);
                        blocked = PreviewWhy != Obstacle.None;
                        return;
                    }
                    if (w.Buses.Stops.ContainsKey(Grid.Index(h)))
                    {
                        PreviewWhy = w.WhyBusStopStays(h);
                        blocked = PreviewWhy != Obstacle.None;
                        return;
                    }
                    PreviewWhy = w.WhyNoBusStop(h);
                    blocked = PreviewWhy != Obstacle.None;
                    if (blocked) return;
                    cost = BusNetwork.StopCost;
                    if (w.BusLinesThrough(h) is { Count: > 0 } past) col = new Color(Palette.BusLine(w.Buses.Line(past[0])!.Color), 0.8f);
                });
                break;
            case Tool.Crosswalk:
                cells.Add(h);
                col = new Color(1, 1, 1, 0.55f);
                height = 0.5f;
                _main.Host.ReadLocked(w =>
                {
                    PreviewWhy = w.WhyNoCrosswalk(h);
                    blocked = PreviewWhy != Obstacle.None;
                    if (!blocked && !w.Crossings.Midway(Grid.Index(h))) cost = SimWorld.CrosswalkCost;
                });
                break;
            case Tool.Footbridge:
                cells.Add(h);
                col = new Color(0.55f, 0.8f, 1f, 0.6f);
                height = 0.5f;
                _main.Host.ReadLocked(w =>
                {
                    PreviewWhy = w.WhyNoFootbridge(h);
                    blocked = PreviewWhy != Obstacle.None;
                    if (!blocked && !w.Crossings.Bridge(Grid.Index(h))) cost = SimWorld.FootbridgeCost;
                });
                break;
            case Tool.Walkway:
            {
                RoadLegs(a, h, _legs);
                foreach (var (la, lb) in _legs) Rect(la, lb, cells);
                col = new Color(1f, 0.86f, 0.6f, 0.6f);
                var street = col;
                tints = cells.ConvertAll(_ => street);
                _main.Host.ReadLocked(w =>
                {
                    HashSet<int> onFoot = [], unserved = [], cutOff = [];
                    foreach (var (la, lb) in _legs)
                    {
                        var plan = w.PlanWalkway(la, lb);
                        cost += plan.Cost;
                        if (PreviewWhy == Obstacle.None) PreviewWhy = plan.Why;
                        onFoot.UnionWith(plan.OnFoot);
                        unserved.UnionWith(plan.Unserved);
                        cutOff.UnionWith(plan.CutOff);
                    }
                    cutOff.ExceptWith(onFoot);
                    if (PreviewWhy != Obstacle.None) return;
                    (PreviewOnFoot, PreviewUnserved) = (onFoot.Count + cutOff.Count, unserved.Count);
                    walls = cells.Count;
                    // yellow for what cars no longer get to, red for what goods do not get to either
                    foreach (var id in onFoot.Concat(cutOff))
                    {
                        var b = w.Buildings[id]!;
                        Rect(b.Cell, b.Cell + new Int2(b.Size - 1, b.Size - 1), cells);
                        while (tints.Count < cells.Count) tints.Add(unserved.Contains(id) ? new Color(1f, 0.25f, 0.2f, 0.75f) : new Color(1f, 0.8f, 0.15f, 0.7f));
                    }
                });
                blocked = PreviewWhy != Obstacle.None;
                break;
            }
            case Tool.BusLane:
            {
                var b = RoadEnd(a, h);
                Rect(a, b, cells);
                col = new Color(0.85f, 0.3f, 0.22f, 0.5f);
                height = 0.5f;
                _main.Host.ReadLocked(w =>
                {
                    if (w.Roads.BusLane[Grid.Index(a)]) return;
                    if (!cells.Exists(c => w.Roads.IsRoad(c) && !w.Roads.Highway[Grid.Index(c)])) PreviewWhy = cells.Exists(w.Roads.IsRoad) ? Obstacle.Highway : Obstacle.NoRoad;
                    blocked = PreviewWhy != Obstacle.None;
                    if (blocked) return;
                    foreach (var c in cells)
                        if (w.Roads.IsRoad(c) && !w.Roads.BusLane[Grid.Index(c)]) cost += BusNetwork.LaneCostPerCell;
                });
                break;
            }
            case Tool.Arterial:
            {
                var b = RoadEnd(a, h);
                height = 0.5f;
                ArterialPlan plan = null!;
                _main.Host.ReadLocked(w =>
                {
                    plan = w.PlanArterial(a, b);
                    // the junctions that change and the road between them, and nothing else
                    if (plan.Why == Obstacle.None) Rect(Grid.FromIndex(plan.Junctions[0]), Grid.FromIndex(plan.Junctions[^1]), cells);
                    else Rect(a, b, cells);
                    if (plan.Why == Obstacle.None) cells.RemoveAll(c => !w.Roads.IsRoad(c));
                });
                (PreviewWhy, cost, blocked) = (plan.Why, plan.Cost, plan.Why != Obstacle.None);
                col = plan.On ? ArterialRenderer.Tint : ArterialRenderer.Leaving;
                if (blocked) break;
                if (plan.On) PreviewJunctions = plan.Junctions.Count;
                tints = cells.ConvertAll(c => new Color(col, plan.Junctions.Contains(Grid.Index(c)) ? 0.8f : 0.3f));
                break;
            }
            case Tool.OneWay:
            {
                RoadLegs(a, h, _legs);
                foreach (var (la, lb) in _legs) Rect(la, lb, cells);
                col = new Color(0.55f, 0.8f, 1f, Raised ? 0.6f : 0.45f);
                var (from, to) = _legs[^1];
                var opens = false;
                _main.Host.ReadLocked(w =>
                {
                    foreach (var (la, lb) in _legs) cost += w.QuoteOneWay(la, lb, Raised);
                    PreviewWhy = _legs.Select(l => w.WhyNoOneWay(l.a, l.b, Raised)).FirstOrDefault(o => o != Obstacle.None);
                    opens = w.RunsOneWay(from, to, Raised);
                });
                blocked = PreviewWhy != Obstacle.None;
                if (Raised) lift = _ => Interchange.DeckHeight;
                // the way it will be driven; none where it is opened both ways again
                if (from == to || opens || blocked) break;
                Point(from, to, to.X == from.X ? to.Y > from.Y ? Dir4.S : Dir4.N : to.X > from.X ? Dir4.E : Dir4.W, (Raised ? Interchange.DeckHeight : 0) + 1);
                break;
            }
            case Tool.CopyZones when _copied is null:
                Rect(a, h, cells);
                col = new Color(1, 1, 1, 0.3f);
                height = 0.4f;
                break;
            case Tool.CopyZones:
            {
                col = new Color(1, 1, 1, 0.3f);
                tints = [];
                var at = PasteAt(h);
                _main.Host.ReadLocked(w =>
                {
                    foreach (var z in _copied!)
                    {
                        var c = at + z.Offset;
                        if (!Grid.InBounds(c)) continue;
                        cells.Add(c);
                        tints.Add(w.CanZone(c) ? ZoneTint(z) : new Color(1f, 0.2f, 0.2f, 0.55f));
                    }
                    cost = w.QuotePasteZones(at, _copied!);
                });
                break;
            }
            case Tool.BusLine:
                cells.Add(h);
                col = new Color(1, 1, 1, 0.3f);
                height = 0.4f;
                _main.Host.ReadLocked(w =>
                {
                    var next = _lineStops.Count > 0 ? BusStopNear(w, h) : null;
                    if (next == NextStop) return;
                    NextStop = next;
                    PendingVersion++;
                });
                _lastPreviewEnd = null;
                break;
            default:
                cells.Add(h);
                col = new Color(1, 1, 1, 0.35f);
                break;
        }
        PreviewCost = cost;
        Displace(a, h, carried, cells);
        long money = 0;
        var bond = false;
        // metro works can go on a bond, so a lack of cash alone does not rule them out
        _main.Host.ReadLocked(w => (money, bond) = (w.Budget.Money, (Tool is Tool.Station or Tool.MetroLine || carried == BuildingKind.MetroStation) && w.Budget.CanIssueBond(w.MetroBill(cost))));
        if (Tool is Tool.Station or Tool.MetroLine) _main.Host.ReadLocked(w => money += w.MetroCredit);
        PreviewAffordable = cost <= money || bond;
        if (!PreviewAffordable || blocked) col = new Color(1f, 0.2f, 0.2f, 0.55f);
        var ghostTint = !PreviewAffordable || blocked ? new Vector3(1f, 0.3f, 0.25f) : new Vector3(0.55f, 0.85f, 1f);
        _modelMat.SetShaderParameter("tint", ghostTint);
        // in the plain view it stands there as it will look, to be judged against its neighbours
        _model.MaterialOverride = !PreviewAffordable || blocked || _main.Domains.ClayOn || _main.Domains.Current == Domain.None ? _modelMat : null;

        _laid = cells;
        _ghost.InstanceCount = cells.Count + _unserved.Count;
        for (var i = 0; i < cells.Count; i++)
        {
            var c = cells[i];
            var pos = new Vector3((c.X + 0.5f) * Grid.CellMeters, lifts?[i] ?? lift?.Invoke(c) ?? 0, (c.Y + 0.5f) * Grid.CellMeters);
            _ghost.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(new Vector3(1, i >= walls ? 14 : height, 1)), pos));
            _ghost.SetInstanceColor(i, tints is not null && PreviewAffordable && !blocked ? tints[i] : col);
        }
        for (var i = 0; i < _unserved.Count; i++)
        {
            var pos = new Vector3((_unserved[i].X + 0.5f) * Grid.CellMeters, 0, (_unserved[i].Y + 0.5f) * Grid.CellMeters);
            _ghost.SetInstanceTransform(cells.Count + i, new Transform3D(Basis.Identity.Scaled(new Vector3(1, 1.5f, 1)), pos));
            _ghost.SetInstanceColor(cells.Count + i, Unserved);
        }
    }

    /// <summary>Colours the cells zoning cannot go on red, and says why when that is all of them.</summary>
    private (List<Color> Tints, bool Blocked) Refused(List<Int2> cells, Color col)
    {
        List<Obstacle> why = [];
        _main.Host.ReadLocked(w => why = cells.ConvertAll(w.WhyNoZone));
        var verge = why.Contains(Obstacle.BesideHighway);
        var none = why.Count > 0 && !why.Contains(Obstacle.None);
        if (none) PreviewWhy = verge ? Obstacle.BesideHighway : why[0];
        PreviewSkipsVerge = verge && !none;
        return (why.ConvertAll(o => o == Obstacle.None ? col : new Color(1f, 0.2f, 0.2f, 0.55f)), none);
    }

    /// <summary>Finds out what would make way for the thing in hand, or which building will not.</summary>
    private void Displace(Int2 a, Int2 h, BuildingKind carried, List<Int2> cells)
    {
        PreviewGone = [];
        PreviewInWay = null;
        _main.Host.ReadLocked(w =>
        {
            if (PreviewWhy != Obstacle.None)
            {
                if (PreviewWhy == Obstacle.Building)
                    PreviewInWay = cells.Select(w.BuildingOn).FirstOrDefault(b => b is { Kind: not BuildingKind.Zoned } && (Tool != Tool.Move || b.Id != _moving)) is { } inWay ? NameOf(inWay) : null;
                return;
            }
            HashSet<int> gone = [];
            switch (Tool)
            {
                case Tool.Road2 or Tool.Road4 or Tool.Road6:
                    foreach (var (la, lb) in _legs) gone.UnionWith(Raised ? w.DisplacedByDeck(la, lb) : w.DisplacedByRoad(la, lb, Lanes(Tool)));
                    break;
                case Tool.OwnHighway when (_asked ?? Straight(a, h)) is var line: gone = w.DisplacedByHighway(line.Edge, line.End); break;
                case Tool.Walkway:
                    foreach (var (la, lb) in _legs) gone.UnionWith(w.DisplacedByRoad(la, lb, 2));
                    break;
                case Tool.OneWay:
                    foreach (var (la, lb) in _legs) gone.UnionWith(w.DisplacedByOneWay(la, lb, Raised));
                    break;
                case Tool.Ramp when RampAt(h) is { } ramp: gone = w.DisplacedByRamp(ramp); break;
                case var _ when Shape(Tool) is { } shape: if (w.JunctionNear(h, shape, Across) is { } centre) gone = w.DisplacedByInterchange(centre, shape, Across); break;
                case var _ when Circle(Tool) is { } round: gone = w.DisplacedByRoundabout(w.RoundaboutCentre(h, round), round); break;
                case Tool.ZoneR or Tool.ZoneC: gone = w.DisplacedByZone(a, h, Tool == Tool.ZoneR ? ZoneType.Residential : ZoneType.Commercial, LowDensity); break;
                case Tool.IndM or Tool.IndL or Tool.IndE or Tool.IndH: gone = w.DisplacedByIndustry(a, h, Kind(Tool)); break;
                case Tool.CopyZones when _copied is not null: gone = w.DisplacedByPaste(PasteAt(h), _copied); break;
                case Tool.MetroLine when w.CanPlacePortal(h): gone = w.DisplacedByLot(h, BuildingKind.MetroPortal); break;
                case Tool.Move: gone = w.DisplacedByLot(h, carried, _moving); break;
                case var _ when Placed(Tool) is { } kind: gone = w.DisplacedByLot(h, kind); break;
            }
            PreviewGone = gone.GroupBy(id => NameOf(w.Buildings[id]!)).Select(g => (g.Key, g.Count())).OrderByDescending(g => g.Item2).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
        });
    }

    /// <summary>The key of what a building is called.</summary>
    private static string NameOf(Building b) =>
        b.Kind != BuildingKind.Zoned ? b.Kind.ToString()
        : b.Zone == ZoneType.Industrial ? IndustryPanel.KeyOf(b.Industry)
        : (b.Zone == ZoneType.Residential ? "ZoneR" : "ZoneC") + (b.Low ? ".low" : ".high");

    /// <summary>The colour a cell of copied zoning has under the pointer, as its own zone tool would paint it.</summary>
    private Color ZoneTint(ZoneCell z)
    {
        if (z.Industry != IndustryKind.None)
        {
            var ind = new Color(Palette.Industry(z.Industry), 0.5f);
            return _main.Domains.ClayOn ? new Color(ind.Darkened(0.2f), 0.8f) : ind;
        }
        var col = z.Zone == ZoneType.Residential ? Palette.ZoneR : Palette.ZoneC;
        if (z.Low) col = col.Lerp(Colors.White, 0.45f);
        col.A = z.Low ? 0.3f : 0.45f;
        return _main.Domains.ClayOn ? new Color(col.Darkened(z.Low ? 0.1f : 0.25f), z.Low ? 0.6f : 0.8f) : col;
    }

    private static void Rect(Int2 a, Int2 b, List<Int2> into)
    {
        for (var y = Math.Min(a.Y, b.Y); y <= Math.Max(a.Y, b.Y); y++)
        for (var x = Math.Min(a.X, b.X); x <= Math.Max(a.X, b.X); x++)
            if (Grid.InBounds(new Int2(x, y))) into.Add(new Int2(x, y));
    }
}
