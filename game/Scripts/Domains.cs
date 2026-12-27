using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>A field of city life the player can look at on its own: picking one of its tools opens its map.</summary>
public enum Domain { None, Roads, Homes, Shops, Industry, Power, Water, Sewage, Garbage, Education, Parks, Police, Fire, Health, Metro, Bus, Parking, Money, People, Events, Building }

/// <summary>
/// One way of looking at a domain. <paramref name="Clay"/>: the city turns pale and is coloured by the data;
/// <paramref name="Ramp"/>: 0 no scale, 1 a bad-to-good scale, 2 a "how much" scale in the domain's colour, 3 a good-to-bad scale;
/// <paramref name="Highlight"/>: the vehicle kind that keeps its colour.
/// </summary>
public sealed record MapView(string Key, bool Clay = true, bool Traffic = false, int Pipes = 0, bool Routes = false, int Ramp = 0, byte Highlight = 255, bool Live = false, bool Crisp = false);

/// <summary>
/// The domain maps: paints one colour per city cell into the texture every pale surface reads, and keeps the figures,
/// columns and markers that go with the view in hand.
/// </summary>
public partial class Domains : Node3D
{
    public bool ShowsCommutes => Active?.Key is "homes.commute" or "shops.commute" or "industry.commute" or "building.commute";
    /// <summary>The building whose people are being watched on their way to work, if any.</summary>
    public CommuteWatch? Commute;
    /// <summary>What there is to see of the one building whose map is open.</summary>
    public BuildingWatch? Building;
    /// <summary>The views its map has, and whether people live in it.</summary>
    public TripView[] BuildingViews { get; private set; } = [];
    public bool BuildingIsHome { get; private set; }
    private (int, int, int) _watched = (-1, -1, -1);
    /// <summary>The car park in hand or picked.</summary>
    public CarParkRenderer? CarParks;
    private readonly HashSet<int> _reached = [];

    public static readonly Dictionary<Domain, MapView[]> Views = new()
    {
        [Domain.Money] = [new("money.normal", Clay: false), new("money.tax"), new("money.cost")],
        [Domain.People] = [new("people.normal", Clay: false), new("people.now", Live: true), new("people.homes"), new("people.commute", Ramp: 1), new("people.work")],
        [Domain.Roads] = [new("roads.normal", Clay: false), new("roads.traffic", Traffic: true, Ramp: 1), new("roads.commute", Ramp: 1)],
        [Domain.Homes] = [new("homes.normal", Clay: false), new("homes.use", Crisp: true), new("homes.level", Crisp: true), new("homes.value", Ramp: 1), new("homes.happiness", Ramp: 1), new("homes.fill", Ramp: 1), new("homes.commute", Ramp: 1)],
        [Domain.Shops] = [new("shops.normal", Clay: false), new("shops.use", Crisp: true), new("shops.level", Crisp: true), new("shops.footfall", Crisp: true), new("shops.commute", Ramp: 1), new("shops.freight", Ramp: 1, Live: true)],
        [Domain.Industry] = [new("industry.normal", Clay: false), new("industry.kind", Crisp: true), new("industry.open"), new("industry.commute", Ramp: 1), new("industry.freight", Ramp: 1)],
        [Domain.Power] = [new("power.normal", Clay: false), new("power.reach", Ramp: 1)],
        [Domain.Water] = [new("water.normal", Clay: false), new("water.reach", Ramp: 1, Pipes: 1)],
        [Domain.Sewage] = [new("sewage.normal", Clay: false), new("sewage.reach", Ramp: 1, Pipes: 2)],
        [Domain.Garbage] = [new("garbage.normal", Clay: false), new("garbage.piles", Ramp: 1, Highlight: SimWorld.KindGarbage, Live: true)],
        [Domain.Education] = [new("edu.normal", Clay: false), new("edu.level", Ramp: 1), new("edu.school1", Ramp: 2), new("edu.school2", Ramp: 2), new("edu.campus", Ramp: 2)],
        [Domain.Parks] = [new("parks.normal", Clay: false), new("parks.reach", Ramp: 2), new("parks.value", Ramp: 1), new("parks.visitors", Ramp: 2), new("parks.traffic", Highlight: KindVisitor, Live: true)],
        [Domain.Police] = [new("police.normal", Clay: false), new("police.crime", Ramp: 1), new("police.reach", Ramp: 2), new("police.patrol", Ramp: 2, Highlight: KindPolice, Live: true), new("police.live", Highlight: KindPolice, Live: true)],
        [Domain.Fire] = [new("fire.normal", Clay: false), new("fire.live", Highlight: KindFireEngine, Live: true), new("fire.risk", Ramp: 1), new("fire.minutes", Ramp: 1), new("fire.reach", Ramp: 2)],
        [Domain.Health] = [new("health.normal", Clay: false), new("health.live", Highlight: KindAmbulance, Live: true), new("health.level", Ramp: 1), new("health.minutes", Ramp: 1), new("health.reach", Ramp: 2)],
        [Domain.Metro] = [new("metro.normal", Clay: false), new("metro.lines", Ramp: 2), new("metro.value", Ramp: 2), new("metro.waiting", Live: true), new("metro.boarded", Live: true)],
        [Domain.Parking] = [new("parking.normal", Clay: false), new("parking.reach", Live: true)],
        [Domain.Events] = [new("events.normal", Clay: false), new("events.venues", Highlight: KindVisitor, Live: true)],
        // in the order of TripView
        [Domain.Building] = [new("building.commute"), new("building.freight"), new("building.customers")],
        [Domain.Bus] = [new("bus.normal", Clay: false), new("bus.routes", Routes: true, Ramp: 2, Highlight: SimWorld.KindBus, Live: true), new("bus.waiting", Routes: true, Highlight: SimWorld.KindBus, Live: true)],
    };

    public const byte KindPolice = 5, KindVisitor = 6, KindFireEngine = 7, KindAmbulance = 8;

    /// <summary>The building picked to hold an event at, which stands out among the others; -1 for none.</summary>
    public int EventVenue
    {
        get => _eventVenue;
        set { if (_eventVenue != value) { _eventVenue = value; _dirty = true; } }
    }
    private int _eventVenue = -1;
    /// <summary>The kind of event in hand: only the places for it keep a colour.</summary>
    public EventKind? EventInHand
    {
        get => _eventInHand;
        set { if (_eventInHand != value) { _eventInHand = value; _dirty = true; } }
    }
    private EventKind? _eventInHand;

    /// <summary>The kinds of building an event can be held at.</summary>
    private static readonly BuildingKind[] EventVenues = [EventSpecs.Venue(EventKind.Election), EventSpecs.Venue(EventKind.Sports), EventSpecs.Venue(EventKind.Concert)];

    /// <summary>The kinds of land (rows of <see cref="Palette.Use"/>) a land-use view paints.</summary>
    public static int[] UseRows(string view) => view switch
    {
        "homes.use" => [0],
        "shops.use" => [1, 2],
        _ => [3, 4, 5, 6],
    };

    public static Domain Of(Tool t) => t switch
    {
        Tool.Road2 or Tool.Road4 or Tool.Road6 or Tool.Ramp or Tool.OneWay or Tool.Diamond or Tool.Trumpet or Tool.Cloverleaf or Tool.Roundabout or Tool.SmallRoundabout or Tool.LargeRoundabout or Tool.Crosswalk or Tool.Arterial => Domain.Roads,
        Tool.ZoneR => Domain.Homes,
        Tool.ZoneC => Domain.Shops,
        Tool.IndM or Tool.IndL or Tool.IndE or Tool.IndH => Domain.Industry,
        Tool.Power => Domain.Power,
        Tool.Water => Domain.Water,
        Tool.Sewage => Domain.Sewage,
        Tool.Dump => Domain.Garbage,
        Tool.School1 or Tool.School2 or Tool.University => Domain.Education,
        Tool.ParkS or Tool.ParkL or Tool.Playground or Tool.Sports or Tool.Amusement => Domain.Parks,
        Tool.Police => Domain.Police,
        Tool.Fire => Domain.Fire,
        Tool.Clinic => Domain.Health,
        Tool.Station or Tool.MetroLine => Domain.Metro,
        Tool.BusDepot or Tool.CoachTerminal or Tool.BusStop or Tool.BusLine or Tool.BusLane => Domain.Bus,
        Tool.CarPark or Tool.ParkingGarage => Domain.Parking,
        Tool.Event => Domain.Events,
        _ => Domain.None,
    };

    /// <summary>The domain a placed building belongs to (none for what grows in zones).</summary>
    public static Domain Of(BuildingKind k) => k switch
    {
        BuildingKind.PowerPlant => Domain.Power,
        BuildingKind.WaterPump => Domain.Water,
        BuildingKind.SewagePlant => Domain.Sewage,
        BuildingKind.GarbageDump => Domain.Garbage,
        BuildingKind.BusDepot or BuildingKind.CoachTerminal => Domain.Bus,
        BuildingKind.CarPark or BuildingKind.ParkingGarage => Domain.Parking,
        BuildingKind.MetroStation or BuildingKind.MetroPortal => Domain.Metro,
        BuildingKind.ElementarySchool or BuildingKind.HighSchool or BuildingKind.University => Domain.Education,
        BuildingKind.PoliceStation => Domain.Police,
        BuildingKind.FireStation => Domain.Fire,
        BuildingKind.Clinic => Domain.Health,
        var park when Specs.IsPark(park) => Domain.Parks,
        _ => Domain.None,
    };

    /// <summary>What the bulldozer is kept to while a domain's map is open; null, for everything, without one or on those about the whole city.</summary>
    public static Scope? ScopeOf(Domain d) => d switch
    {
        Domain.None or Domain.Money or Domain.People or Domain.Events or Domain.Building => null,
        Domain.Homes => new Scope(Zone: ZoneType.Residential),
        Domain.Shops => new Scope(Zone: ZoneType.Commercial),
        Domain.Industry => new Scope(Zone: ZoneType.Industrial),
        _ => new Scope(Roads: d == Domain.Roads, Buses: d == Domain.Bus, Kinds: Array.FindAll(Enum.GetValues<BuildingKind>(), k => Of(k) == d)),
    };

    public static (string icon, Color tint) Look(Domain d) => d switch
    {
        Domain.Roads => ("road4", new Color(0.86f, 0.88f, 0.92f)),
        Domain.Homes => ("zoneR", Palette.ZoneR),
        Domain.Shops => ("zoneC", Palette.ZoneC),
        Domain.Industry => ("zoneI", Palette.ZoneI),
        Domain.Power => ("power", Palette.Power),
        Domain.Water => ("water", Palette.Water),
        Domain.Sewage => ("sewage", Palette.Sewage),
        Domain.Garbage => ("garbage", Palette.Garbage),
        Domain.Education => ("university", new Color(0.72f, 0.6f, 1f)),
        Domain.Parks => ("parkL", new Color(0.5f, 0.85f, 0.45f)),
        Domain.Police => ("police", new Color(0.45f, 0.65f, 1f)),
        Domain.Fire => ("fire", new Color(1f, 0.55f, 0.3f)),
        Domain.Health => ("clinic", new Color(0.4f, 0.85f, 0.75f)),
        Domain.Metro => ("metro", new Color(0.45f, 0.75f, 1f)),
        Domain.Bus => ("bus", Palette.Bus),
        Domain.Parking => ("parking", Palette.Parking),
        Domain.Money => ("coin", new Color(1f, 0.82f, 0.3f)),
        Domain.People => ("people", new Color(0.62f, 0.85f, 1f)),
        Domain.Events => ("event", EventPanel.Tint),
        Domain.Building => ("pin", new Color(0.55f, 0.95f, 1f)),
        _ => ("inspect", Colors.White),
    };

    public Domain Current { get; private set; }
    public int ViewIndex { get; private set; }
    public MapView? Active => Current == Domain.None ? null : Views[Current][ViewIndex];
    /// <summary>The city is shown pale right now (or on its way there).</summary>
    public bool ClayOn => Active is { Clay: true };
    public event Action? Changed;

    /// <summary>Figures for the panel: icon, text key, value.</summary>
    public readonly List<(string icon, string key, string value)> Stats = new();
    /// <summary>Figures of every kind of industry, by <see cref="IndustryKind"/>; kept up to date while its map is open.</summary>
    public readonly IndustryFigures[] Industry = new IndustryFigures[IndustrySpecs.Kinds];
    /// <summary>The cell under the mouse, and on the zoning and industry maps what keeps everybody off it.</summary>
    public Int2? Pointer;
    public IndustryBlock PointedBlock { get; private set; }
    /// <summary>What the open map's service has to carry; rewritten along with <see cref="Stats"/>.</summary>
    public Pressure Load { get; private set; }
    /// <summary>Bumped whenever <see cref="Stats"/> is rewritten.</summary>
    public int StatsVersion { get; private set; }

    /// <summary>Placed buildings on the land value map: brighter than any grade a home can have.</summary>
    public static readonly Color Lifts = new(0.05f, 0.85f, 0.2f), Spoils = new(1f, 0.05f, 0.05f);
    /// <summary>How far something that does its surroundings good reaches, on every map that shows that.</summary>
    public static readonly Color Boon = new(0.16f, 0.70f, 0.32f);
    /// <summary>The columns of people: metro, bus and parks, and those one vehicle cannot take.</summary>
    private static readonly Color MetroBar = new(0.05f, 0.45f, 1f), BusBar = new(1f, 0.5f, 0f), ParkBar = new(0.05f, 0.72f, 0.2f), CrowdBar = new(1f, 0.1f, 0.08f);
    public static readonly Color Good = new(0.30f, 0.76f, 0.46f), Mid = new(0.98f, 0.80f, 0.25f), Bad = new(0.93f, 0.30f, 0.25f), Vacant = new(0.36f, 0.41f, 0.48f);

    /// <summary>Columns on homes, shops and workplaces, and of people without work and posts without people.</summary>
    public static readonly Color HomeBar = new(0.1f, 0.75f, 0.25f), ShopBar = new(0.1f, 0.5f, 1f), FirmBar = new(1f, 0.6f, 0.05f), IdleBar = new(1f, 0.1f, 0.08f), OpenBar = new(0.1f, 0.5f, 1f);

    private static Color BarOf(Building b) => b.Zone switch { ZoneType.Residential => HomeBar, ZoneType.Commercial => ShopBar, _ => FirmBar };

    /// <summary>What the colours of a view's columns stand for; empty when a scale or nothing explains them.</summary>
    public static (Color color, string key)[] Legend(string view) => view switch
    {
        "money.tax" or "people.now" => [(HomeBar, "key.homes"), (ShopBar, "key.shops"), (FirmBar, "key.firms")],
        "money.cost" => [(IdleBar, "key.cost")],
        "people.homes" => [(HomeBar, "key.residents")],
        "people.work" => [(IdleBar, "key.jobless"), (OpenBar, "key.open")],
        "parking.reach" => [(Palette.Parking, "key.parkReach"), (SpacesTone(ManyShort), "key.parkShort")],
        _ => [],
    };

    /// <summary>So many missing spaces are drawn as dark as it gets: a car park on the ground has twice as many.</summary>
    private const int ManyShort = 40;

    /// <summary>A building by the spaces it was short of yesterday: amber, the darker the more; the blue of car parks where there were enough.</summary>
    public static Color SpacesTone(int missing) =>
        missing <= 0 ? Palette.Parking : new Color(1f, 0.82f, 0.4f).Lerp(new Color(0.72f, 0.33f, 0.02f), Mathf.Sqrt(Mathf.Min(1, missing / (float)ManyShort)));

    public static Color Grade(float t) => t < 0.5f ? Bad.Lerp(Mid, Mathf.Clamp(t * 2, 0, 1)) : Mid.Lerp(Good, Mathf.Clamp(t * 2 - 1, 0, 1));

    /// <summary>How a mall does with this share of the customers it needs: red below half, green from enough.</summary>
    public static Color CustomerTone(float rate) => Grade((rate - CommerceSpecs.WeakRate) / (1 - CommerceSpecs.WeakRate));

    /// <summary>Cells per land use, in the order of <see cref="Palette.Use"/>.</summary>
    public readonly int[] UseCells = new int[7];
    /// <summary>Buildings at each level.</summary>
    public readonly int[] LevelCounts = new int[3];
    /// <summary>Cells that have customers for a mall of level 1, 2 and 3, and those that have not.</summary>
    public readonly int[] FootfallCells = new int[4];
    private int _focus = -1;
    /// <summary>The row of the panel's table under the mouse: only its class stays lit; -1 for all.</summary>
    public int Focus
    {
        get => _focus;
        set { if (_focus != value) { _focus = value; _dirty = true; } }
    }
    /// <summary>How far the city is into the pale look, 0..1.</summary>
    public float Pale => _clay;

    private readonly byte[] _buf = new byte[Grid.CellCount * 4];
    private readonly float[] _walk = new float[Grid.CellCount];
    private Image _img = null!;
    private ImageTexture _tex = null!;
    private float _clay;
    private byte _marked = 255;
    private string _eventIcon = "crime";
    private bool _dirty = true;
    private int _version = -1;
    private double _sinceRepaint, _sinceStats = 1;

    // columns on buildings and markers over events
    private MultiMesh _marks = null!, _cars = null!, _stuck = null!, _bars = null!, _unstocked = null!;
    private readonly List<(Transform3D at, Color color)> _barAt = new();
    private readonly List<Vector3> _unstockedAt = new(), _markAt = new(), _carAt = new(), _stuckAt = new();

    public override void _Ready()
    {
        _img = Image.CreateEmpty(Grid.Size, Grid.Size, false, Image.Format.Rgba8);
        _tex = ImageTexture.CreateFromImage(_img);
        RenderingServer.GlobalShaderParameterSet("domain_map", _tex.GetRid());
        RenderingServer.GlobalShaderParameterSet("clay", 0f);
        _marks = NewMarks("crime", new Color(0.86f, 0.2f, 0.2f));
        _cars = NewMarks("police", new Color(0.2f, 0.4f, 0.9f));
        _stuck = NewMarks("police", Bad);
        _unstocked = NewMarks("box", Bad);
        var column = new MeshKit();
        column.Box(new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 1, 0.5f), Colors.White);
        var columnMat = Shaders.Make(Fx.Column);
        columnMat.NextPass = Shaders.Make(Fx.ColumnInside);
        _bars = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = column.ToMesh(columnMat),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _bars, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>The bubble over a highlighted vehicle; urgent ones turn red when they stand still.</summary>
    private static (string icon, Color tint, bool urgent)? CarLook(byte kind) => kind switch
    {
        KindPolice => ("police", new Color(0.2f, 0.4f, 0.9f), true),
        KindFireEngine => ("fire", new Color(0.95f, 0.45f, 0.15f), true),
        KindAmbulance => ("clinic", new Color(0.1f, 0.65f, 0.55f), true),
        KindVisitor => ("parkL", new Color(0.25f, 0.65f, 0.25f), false),
        SimWorld.KindGarbage => ("garbage", new Color(0.35f, 0.6f, 0.2f), false),
        _ => null,
    };

    private static void SetIcon(MultiMesh mm, string icon, Color tint, bool filled = false) =>
        ((ShaderMaterial)((QuadMesh)mm.Mesh).Material).SetShaderParameter("tex", Icons.Bubble(icon, tint, filled));

    /// <summary>A column standing on a place: how tall says how many. <paramref name="lot"/>: cells across of the building it stands in and shows through.</summary>
    private void Bar(Vector3 foot, float side, float height, Color color, int lot = 0)
    {
        height = Mathf.Max(height, 1.5f);
        _barAt.Add((new Transform3D(Basis.Identity.Scaled(new Vector3(side, height, side)), foot), color.SrgbToLinear() with { A = lot / 8f }));
    }

    private void PlaceBars()
    {
        _bars.InstanceCount = _barAt.Count;
        for (var i = 0; i < _barAt.Count; i++)
        {
            _bars.SetInstanceTransform(i, _barAt[i].at);
            _bars.SetInstanceColor(i, _barAt[i].color);
        }
    }

    private const float BarTop = 150f;
    /// <summary>The tallest column where every building has one, and how wide they all are: only the height may differ.</summary>
    private const float LotBarTop = 150f, LotBarSide = 8f;
    private int[] _inside = [], _jobless = [];
    private readonly List<(Building b, float value, Color color)> _tall = new();

    /// <summary>
    /// The views that stand a column in every building they are about, all from the ground up: heights can only be
    /// compared from one ground, and a column on a roof would mostly tell how tall the house is.
    /// </summary>
    private void Columns(SimWorld w, string key)
    {
        _tall.Clear();
        if (key is "people.now" or "people.work") w.CountPeople(ref _inside, ref _jobless);
        // a scale of its own where there is one; otherwise the tallest is whoever has most
        float full = key switch { "people.commute" => Specs.CommuteFailMinutes, "shops.footfall" => CommerceSpecs.TopTrade, _ => 0 };
        foreach (var b in w.Buildings)
        {
            if (b is null || b.Abandoned) continue;
            var zoned = b.Kind == BuildingKind.Zoned;
            var home = zoned && b.Zone == ZoneType.Residential;
            (float value, Color color) = key switch
            {
                // a mall that took nobody in still shows a red stump
                "shops.footfall" when b.IsMall && b.RecentCustomers.Length > 0 && SimWorld.CustomerRate(b) is var rate => (Math.Clamp(rate, 0.01f, CommerceSpecs.TopTrade), CustomerTone(rate)),
                "money.tax" when zoned => (b.TaxPaid, BarOf(b)),
                "money.cost" when !zoned => (Specs.UtilityUpkeep(b.Kind, w.UpkeepFactor), IdleBar),
                "people.now" when zoned => (_inside[b.Id], BarOf(b)),
                "people.homes" when home => (b.Occupants, HomeBar),
                "people.commute" when zoned => (b.LastDay.Commute, Grade(1 - b.LastDay.Commute / 80f)),
                "people.work" when home => (_jobless[b.Id], IdleBar),
                "people.work" when zoned => (b.Capacity - b.Occupants, OpenBar),
                _ => (0f, default(Color)),
            };
            if (value > 0) _tall.Add((b, value, color));
        }
        if (full == 0) foreach (var t in _tall) full = Math.Max(full, t.value);
        foreach (var (b, value, color) in _tall)
        {
            var foot = CivicRenderer.Center(b.Cell, b.Size);
            var height = LotBarTop * Mathf.Min(1, value / full);
            Bar(foot, LotBarSide, height, color, b.Size);
            // a mall with nothing on the shelves has a sign beside the top of its column
            if (key == "zones.footfall" && b.IsMall && b.Stock == 0) _unstockedAt.Add(foot + new Vector3(LotBarSide, Mathf.Max(height, 1.5f), 0));
        }
    }

    private MultiMesh NewMarks(string icon, Color tint)
    {
        var mat = Shaders.Make(Fx.Bubble);
        mat.SetShaderParameter("tex", Icons.Bubble(icon, tint));
        mat.RenderPriority = 21;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = new QuadMesh { Size = Vector2.One, Material = mat } };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = mm,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(0, -10, 0, Grid.Size * Grid.CellMeters, 400, Grid.Size * Grid.CellMeters),
        });
        return mm;
    }

    /// <summary>The hour screenshots light the plain view for; null, the city's own, in play.</summary>
    public double? Light;

    /// <summary>The view a domain opens on: its data, but for the roads the city as it is.</summary>
    private static int Usual(Domain d) => d == Domain.Roads ? 0 : 1;

    public void Set(Domain d, string view) => Set(d, Array.FindIndex(Views[d], v => v.Key == view));

    /// <summary>Opens a domain's map, on its usual view when none is named.</summary>
    public void Set(Domain d, int view = -1)
    {
        if (view < 0) view = Usual(d);
        if (d == Current && (d == Domain.None || view == ViewIndex)) return;
        Current = d;
        _focus = -1;
        ViewIndex = d == Domain.None ? 0 : Mathf.Clamp(view, 0, Views[d].Length - 1);
        if (Active is not { Clay: false }) Light = null;
        _dirty = true;
        _sinceStats = 1;
        Changed?.Invoke();
    }

    public void SetView(int view) => Set(Current, view);

    /// <summary>Opens the map of one building, or turns the one that is open to another building.</summary>
    public void SetBuilding(TripView[] views, bool home, TripView view)
    {
        // the panel lists the views, so it has to be made anew for other ones
        if (Current == Domain.Building && (home != BuildingIsHome || !views.AsSpan().SequenceEqual(BuildingViews))) Current = Domain.None;
        (BuildingViews, BuildingIsHome) = (views, home);
        Set(Domain.Building, (int)view);
    }

    public void Invalidate() => _version = -1;

    public override void _Process(double delta)
    {
        var target = ClayOn ? 1f : 0f;
        if (_clay != target)
        {
            _clay = Mathf.MoveToward(_clay, target, (float)delta * 5f);
            RenderingServer.GlobalShaderParameterSet("clay", _clay);
        }
        _sinceRepaint += delta;
        _sinceStats += delta;
    }

    /// <summary>Under the sim lock: repaint the map if the city, the view or (for live views) the moment changed.</summary>
    public void Sync(SimWorld w, List<VehicleView> vehicles, Func<Building, Vector3> top)
    {
        var view = Active;
        PointedBlock = Current is Domain.Industry or Domain.Homes or Domain.Shops && Pointer is { } p ? w.LandBlockAt(Grid.Index(p)) : IndustryBlock.None;
        if (_sinceStats >= 0.5)
        {
            _sinceStats = 0;
            Stats.Clear();
            if (view is not null) Figures(w);
            StatsVersion++;
        }
        // the vehicles a view is about are followed every frame, each under its own bubble;
        // an emergency vehicle held up in traffic shows red
        var kind = view?.Highlight ?? 255;
        if (kind != _marked)
        {
            _marked = kind;
            _cars.InstanceCount = 0;
            _stuck.InstanceCount = 0;
            if (CarLook(kind) is { } look)
            {
                SetIcon(_cars, look.icon, look.tint);
                SetIcon(_stuck, look.icon, Bad);
            }
        }
        if (CarLook(kind) is { } shown)
        {
            _carAt.Clear();
            _stuckAt.Clear();
            foreach (var v in vehicles)
                if (v.Kind == kind) (shown.urgent && v.Speed < 1.5f ? _stuckAt : _carAt).Add(new Vector3(v.X, 5, v.Z));
            Place(_cars, _carAt);
            Place(_stuck, _stuckAt);
        }
        var live = view is { Live: true } && _sinceRepaint > 0.4;
        if (view is null || !view.Clay)
        {
            if (_dirty) Clear();
            _dirty = false;
            return;
        }
        if ((Commute?.Version ?? 0, Building?.Version ?? 0, CarParks?.ServedVersion ?? 0) is var watched && watched != _watched) (_watched, _dirty) = (watched, true);
        if (!_dirty && _version == w.CityVersion && !live && _sinceRepaint < 2) return;
        _dirty = false;
        _version = w.CityVersion;
        _sinceRepaint = 0;
        _markAt.Clear();
        _unstockedAt.Clear();
        _barAt.Clear();
        RenderingServer.GlobalShaderParameterSet("domain_crisp", view.Crisp ? 1f : 0f);
        Paint(w, view, top);
        PlaceBars();
        _img.SetData(Grid.Size, Grid.Size, false, Image.Format.Rgba8, _buf);
        _tex.Update(_img);
        Place(_marks, _markAt);
        Place(_unstocked, _unstockedAt);
    }

    private void Clear()
    {
        _marks.InstanceCount = 0;
        _cars.InstanceCount = 0;
        _stuck.InstanceCount = 0;
        _unstocked.InstanceCount = 0;
        _bars.InstanceCount = 0;
    }

    private static void Place(MultiMesh mm, List<Vector3> at)
    {
        mm.InstanceCount = at.Count;
        for (var i = 0; i < at.Count; i++)
        {
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, at[i]));
            mm.SetInstanceCustomData(i, new Color(1, (i * 0.618f) % 1f, 0, 0));
        }
    }

    private void Put(int i, Color c, float a)
    {
        var o = i * 4;
        _buf[o] = (byte)(Mathf.Clamp(c.R, 0, 1) * 255);
        _buf[o + 1] = (byte)(Mathf.Clamp(c.G, 0, 1) * 255);
        _buf[o + 2] = (byte)(Mathf.Clamp(c.B, 0, 1) * 255);
        _buf[o + 3] = (byte)(Mathf.Clamp(a, 0, 1) * 255);
    }

    private void Paint(SimWorld w, MapView view, Func<Building, Vector3> top)
    {
        Array.Clear(_buf);
        var key = view.Key;
        // what does its surroundings good is green whatever the field; what lacks it, or is harmed, is red
        var tint = view.Ramp == 2 ? Boon : Look(Current).tint.Darkened(0.12f);
        var strong = tint.Darkened(0.3f);
        var needs = w.NeedsServices;

        float[]? walk = null;
        if (key is "metro.lines" or "bus.routes")
        {
            // how near the closest station or stop is, 1 at its door to 0 at the end of the walk
            walk = _walk;
            Array.Clear(walk);
            void Stamp(Int2 at, int size, int radius)
            {
                for (var y = at.Y - radius; y < at.Y + size + radius; y++)
                for (var x = at.X - radius; x < at.X + size + radius; x++)
                {
                    if (!Grid.InBounds(new Int2(x, y))) continue;
                    var dx = Math.Max(0, Math.Max(at.X - x, x - (at.X + size - 1)));
                    var dy = Math.Max(0, Math.Max(at.Y - y, y - (at.Y + size - 1)));
                    var near = 1f - Math.Max(dx, dy) / (radius + 1f);
                    var k = Grid.Index(x, y);
                    if (near > walk[k]) walk[k] = near;
                }
            }
            if (key == "metro.lines")
            {
                foreach (var st in w.Buildings)
                    if (st is { Kind: BuildingKind.MetroStation }) Stamp(st.Cell, st.Size, MetroNetwork.WalkRadiusCells);
            }
            else
                foreach (var stop in w.Buses.Stops.Keys) if (!w.Buses.IsOutside(stop)) Stamp(Grid.FromIndex(stop), 1, BusNetwork.WalkRadiusCells);
        }

        var served = CarParks?.Served;
        if (key == "parking.reach")
        {
            _reached.Clear();
            foreach (var one in w.Buildings)
                if (one is not null && w.FreeNear(one.Id) is not null) _reached.Add(one.Id);
        }
        if (key == "shops.footfall") Array.Clear(FootfallCells);
        for (var i = 0; i < Grid.CellCount; i++)
        {
            var id = w.BuildingAt[i];
            var b = id >= 0 ? w.Buildings[id] : null;
            var cell = Grid.FromIndex(i);
            var zoned = b is { Kind: BuildingKind.Zoned, Abandoned: false };
            var home = zoned && b!.Zone == ZoneType.Residential;
            var first = b is not null && b.Cell == cell;
            switch (key)
            {
                case "roads.commute":
                    if (home && b!.LastDay.Commute > 0) Put(i, Grade(1 - b.LastDay.Commute / 80f), 1);
                    break;
                case "homes.value" or "parks.value":
                    if (zoned && (home || key == "parks.value")) Put(i, Grade((b!.LandValue - 0.2f) / 0.7f), 1);
                    else if (b is not null)
                    {
                        // what lifts the land around it, and what spoils it
                        var does = b.Kind == BuildingKind.MetroStation ? w.StationBonusAt(b.Cell) : Specs.LandEffect(b.Kind).Value;
                        if (does != 0) Put(i, does > 0 ? Lifts : Spoils, 1);
                    }
                    // how far that reaches over streets and empty land
                    else if (w.LandLiftAt(cell) is not 0 and var lift) Put(i, lift > 0 ? Lifts : Spoils, 0.12f + 0.5f * Mathf.Min(1, Mathf.Abs(lift) / 0.4f));
                    break;
                case "homes.happiness":
                    if (home && b!.Happiness.Value >= 0) Put(i, Grade(b.Happiness.Value), 1);
                    break;
                case "homes.fill":
                    if (home) Put(i, Grade(b!.Capacity > 0 ? b.Occupants / (float)b.Capacity : 0), 1);
                    break;
                case "homes.use" or "shops.use" or "industry.kind" when w.Zones[i] != ZoneType.None:
                {
                    // a shop goes by what it is, not by what its land was set aside for since
                    var low = zoned && w.Zones[i] != ZoneType.Industrial ? b!.Low : w.LowDensity[i];
                    var row = Palette.UseRow(w.Zones[i], low, w.Industry[i]);
                    // each map paints its own kind of land and leaves the rest as white as everything else
                    if (Focus >= 0 ? row == Focus : Array.IndexOf(UseRows(key), row) >= 0) Put(i, Palette.Use(row), 1);
                    break;
                }
                case "homes.level" or "shops.level":
                    if (zoned && b!.Zone == (key == "homes.level" ? ZoneType.Residential : ZoneType.Commercial) && (Focus < 0 || b!.Level - 1 == Focus)) Put(i, Palette.Level(b!.Level), 1);
                    break;
                // one building and those at the other end of its people's ways; the rest of the city steps back
                case "homes.commute" or "shops.commute" or "industry.commute" or "building.commute" when Commute is { Centre: >= 0 } one:
                    if (b is not null && (b.Id == one.Centre || one.Ends.Contains(b.Id))) Put(i, CommuteRenderer.BuildingTint(b.Zone, b.Id == one.Centre), 1);
                    break;
                case "building.commute" or "building.freight" or "building.customers" when Building is { Centre: >= 0 } its:
                    if (b is not null && (b.Id == its.Centre || its.Ends.Contains(Grid.Index(b.Cell)))) Put(i, CommuteRenderer.BuildingTint(b.Zone, b.Id == its.Centre), 1);
                    break;
                // as it counts towards happiness: best within 15 minutes, worst from 45, and beyond the middle they want to leave
                case "homes.commute":
                    if (home) Put(i, b!.LastDay.Commute > 0 ? Grade(1.5f - b.LastDay.Commute / 30f) : Vacant, 1);
                    break;
                case "shops.commute":
                    if (zoned && b!.Zone == ZoneType.Commercial) Put(i, b.LastDay.Commute > 0 ? Grade(SimWorld.CommuteScoreOf(b.LastDay.Commute)) : Vacant, 1);
                    break;
                case "shops.freight":
                    // the parks are what the malls' shelves hang on, so they show too, as they do on their own map
                    if (zoned && b!.IsMall) Put(i, Grade(b.Stock / (float)CommerceSpecs.StockCap(b.Level)), 1);
                    else if (zoned && b!.IsCornerShop) Put(i, Vacant, 1);
                    else if (b is { Abandoned: false, Industry: IndustryKind.Logistics }) Put(i, Grade(SimWorld.FreightScoreOf(b.LastDay.FreightRatio ?? 1)), 1);
                    break;
                case "shops.footfall" when w.Roads.Lanes[i] == 0 && !w.Water[i] && (b is null || b.Kind == BuildingKind.Zoned):
                {
                    var level = w.MallLevelAt(i);
                    if (level < 0) break;
                    var row = level == 0 ? 3 : level - 1;
                    FootfallCells[row]++;
                    if (Focus < 0 || row == Focus) Put(i, level == 0 ? Bad : Palette.Level(level), 1);
                    break;
                }
                case "power.reach":
                    if (zoned) Put(i, b!.Powered ? Good : Bad, 1);
                    else if (b is { Kind: BuildingKind.PowerPlant }) Put(i, strong, 1);
                    else if (w.Roads.Lanes[i] > 0 && w.PowerReaches(i)) Put(i, tint, 0.75f);
                    break;
                case "industry.open":
                    if (w.Industry[i] != IndustryKind.None)
                        Put(i, b is { Abandoned: false } ? Good : w.IndustryBlockAt(i) != IndustryBlock.None ? Bad : Vacant, 1);
                    break;
                case "industry.commute":
                    if (b is { Abandoned: false } && b.Industry != IndustryKind.None)
                        Put(i, b.LastDay.Commute > 0 ? Grade(SimWorld.CommuteScoreOf(b.LastDay.Commute)) : Vacant, 1);
                    break;
                case "industry.freight":
                    if (b is { Abandoned: false } && b.Industry != IndustryKind.None)
                        Put(i, b.LastDay.FreightRatio is { } slow && IndustrySpecs.RunsLorries(b.Industry) ? Grade(SimWorld.FreightScoreOf(slow)) : Vacant, 1);
                    break;
                case "water.reach":
                    if (zoned) Put(i, b!.Watered ? Good : Bad, 1);
                    else if (b is { Kind: BuildingKind.WaterPump }) Put(i, strong, 1);
                    break;
                case "sewage.reach":
                    if (zoned) Put(i, b!.Sewered ? Good : Bad, 1);
                    else if (b is { Kind: BuildingKind.SewagePlant }) Put(i, strong, 1);
                    break;
                case "garbage.piles":
                    if (zoned) Put(i, b!.TrashPile ? Bad : b.Garbage > 0 ? Mid.Lerp(Good, 0.5f) : Good, 1);
                    else if (b is { Kind: BuildingKind.GarbageDump }) Put(i, strong, 1);
                    break;
                case "edu.level":
                    if (home) Put(i, Grade(b!.Education), 1);
                    else if (b is { Kind: BuildingKind.ElementarySchool or BuildingKind.HighSchool or BuildingKind.University }) Put(i, strong, 1);
                    break;
                case "edu.school1" or "edu.school2":
                {
                    var mine = key == "edu.school1" ? BuildingKind.ElementarySchool : BuildingKind.HighSchool;
                    var near = key == "edu.school1" ? w.ElementaryNear(cell) : w.HighSchoolNear(cell);
                    if (b is not null && b.Kind == mine) Put(i, strong, 1);
                    else if (home) Put(i, near ? tint : Bad, 1);
                    else if (near) Put(i, tint, 0.4f);
                    break;
                }
                case "edu.campus":
                {
                    // the firms that want graduates, and whether a university stands near enough to add to what they pay
                    var wants = Shared.SchoolingNeeded(b is { Kind: BuildingKind.Zoned } ? b.Industry : w.Industry[i]) != Schooling.None;
                    var near = b is not null ? w.CampusNear(b) : w.CampusAt(cell);
                    if (b is { Kind: BuildingKind.University }) Put(i, strong, 1);
                    else if (wants) Put(i, near ? tint : Vacant, 1);
                    else if (near) Put(i, tint, 0.4f);
                    break;
                }
                case "parks.reach":
                {
                    var lift = w.ParkBonusAt(cell);
                    if (b is not null && Specs.IsPark(b.Kind)) Put(i, strong, 1);
                    else if (lift > 0) Put(i, tint, 0.25f + 0.7f * Mathf.Clamp(lift / Specs.LargeParkBonus, 0, 1));
                    break;
                }
                case "parks.visitors":
                    if (b is not null && Specs.IsPark(b.Kind))
                    {
                        // how full it is right now; a full one turns people away
                        var full = Specs.ParkCapacity(b.Kind);
                        var share = Mathf.Min(1, b.VisitorsNow / (float)full);
                        Put(i, tint.Lightened(0.5f).Lerp(strong, share), 1);
                        if (first) Bar(CivicRenderer.Center(b.Cell, b.Size), Mathf.Min(b.Size * 10f, 22f), BarTop * share, b.VisitorsNow >= full ? CrowdBar : ParkBar);
                    }
                    break;
                case "parks.traffic":
                    if (b is not null && Specs.IsPark(b.Kind)) Put(i, strong, 1);
                    break;
                case "events.venues":
                    // wherever something can be held; the place picked, and that of the event under way, stand out
                    if (b is { AccessCell: >= 0 } && (_eventInHand is { } held ? b.Kind == EventSpecs.Venue(held) : Array.Exists(EventVenues, k => k == b.Kind)))
                    {
                        var marked = b.Id == _eventVenue || w.Crowd.Running is { } on && (on.Venue == b.Id || on.Venue < 0 && b.Kind == EventSpecs.Venue(on.Kind));
                        Put(i, marked ? strong : tint.Lightened(0.35f), 1);
                    }
                    break;
                case "police.crime" or "police.live":
                    // while something happens only that has a colour
                    if (zoned && !view.Live) Put(i, Grade(1 - b!.Crime * 1.7f), 1);
                    else if (b is { Kind: BuildingKind.PoliceStation }) Put(i, strong, 1);
                    break;
                case "police.reach":
                    Cover(i, b, w.PoliceAt(cell), BuildingKind.PoliceStation, zoned, needs);
                    break;
                case "police.patrol":
                {
                    var seen = w.PatrolAt(cell);
                    if (b is { Kind: BuildingKind.PoliceStation }) Put(i, strong, 1);
                    else if (seen > 0.02f) Put(i, tint, 0.15f + 0.8f * seen);
                    break;
                }
                case "metro.waiting" or "metro.boarded":
                    if (b is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal }) Put(i, strong, 1);
                    break;
                case "metro.value":
                {
                    var lift = w.StationBonusAt(cell);
                    if (b is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal }) Put(i, strong, 1);
                    else if (lift > 0) Put(i, tint, zoned ? 1 : 0.35f);
                    break;
                }
                case "parking.reach":
                {
                    if (b is null || b.Abandoned) break;
                    var missing = w.SpacesShort(b.Id);
                    if (Specs.IsCarPark(b.Kind)) Put(i, strong, 1);
                    // with one in hand or picked, what is in its reach stands out among the rest
                    else if (missing > 0 || _reached.Contains(b.Id) || served!.Contains(b.Id)) Put(i, SpacesTone(missing), served!.Count == 0 || served.Contains(b.Id) ? 1 : 0.35f);
                    break;
                }
                case "metro.lines" or "bus.routes":
                    if (b is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal } && key == "metro.lines") Put(i, strong, 1);
                    else if (walk![i] > 0) Put(i, tint.Lightened(0.3f), (zoned ? 0.35f : 0.15f) + 0.6f * walk[i]);
                    break;
                case "fire.live" or "fire.risk":
                    if (zoned && !view.Live) Put(i, Grade(1 - b!.FireRisk * 1.6f), 1);
                    else if (b is { Kind: BuildingKind.FireStation }) Put(i, strong, 1);
                    break;
                case "health.live" or "health.level":
                    if (home && !view.Live) Put(i, Grade(b!.Health), 1);
                    else if (b is { Kind: BuildingKind.Clinic }) Put(i, strong, 1);
                    break;
                case "fire.minutes" or "health.minutes":
                {
                    var fire = key == "fire.minutes";
                    if (b is not null && b.Kind == (fire ? BuildingKind.FireStation : BuildingKind.Clinic)) Put(i, strong, 1);
                    else if (fire ? zoned : home)
                    {
                        var minutes = fire ? w.FireMinutesAt(cell) : w.AmbulanceMinutesAt(cell);
                        Put(i, float.IsFinite(minutes) ? Grade(1 - minutes / 30f) : Bad, 1);
                    }
                    break;
                }
                case "fire.reach":
                    Cover(i, b, w.FireAt(cell), BuildingKind.FireStation, zoned, needs);
                    break;
                case "health.reach":
                    Cover(i, b, w.ClinicAt(cell), BuildingKind.Clinic, home, needs);
                    break;
            }
        }
        void Mark(Int2 c) => _markAt.Add(w.BuildingOn(c) is { } on ? top(on) : new Vector3((c.X + 0.5f) * Grid.CellMeters, 5, (c.Y + 0.5f) * Grid.CellMeters));
        var changes = Current is Domain.Metro or Domain.Bus;
        var events = key switch { "police.live" => "crime", "fire.live" => "fire", "health.live" => "clinic", _ => changes ? "transfer" : null };
        if (events is not null && events != _eventIcon) SetIcon(_marks, _eventIcon = events, changes ? Palette.Stop : new Color(0.86f, 0.2f, 0.2f), filled: changes);
        // bus stops where people change to or from the metro
        if (changes)
            foreach (var stop in w.Buses.Stops.Keys)
                if (w.IsInterchange(Grid.FromIndex(stop))) Mark(Grid.FromIndex(stop));
        if (Current is Domain.Money or Domain.People || key == "shops.footfall") Columns(w, key);
        if (key is "metro.waiting" or "metro.boarded")
        {
            var waiting = key == "metro.waiting";
            var full = waiting ? MetroNetwork.TrainCapacity / 2 : 50;
            foreach (var st in w.Buildings)
                if (st is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal }) full = Math.Max(full, waiting ? w.Metro.Waiting(st.Id) : Math.Max(st.BoardedToday, st.BoardedYesterday));
            foreach (var st in w.Buildings)
            {
                if (st is not { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal }) continue;
                var count = waiting ? w.Metro.Waiting(st.Id) : Math.Max(st.BoardedToday, st.BoardedYesterday);
                // red when more people wait than one train can take
                Bar(CivicRenderer.Center(st.Cell, st.Size), 14, BarTop * count / full, waiting && count > MetroNetwork.TrainCapacity ? CrowdBar : MetroBar);
            }
        }
        if (key == "bus.waiting")
        {
            var busiest = 8;
            foreach (var stop in w.Buses.Stops.Values) if (!w.Buses.IsOutside(stop.Cell)) busiest = Math.Max(busiest, stop.Waiting);
            foreach (var stop in w.Buses.Stops.Values)
            {
                if (w.Buses.IsOutside(stop.Cell)) continue;
                var c = Grid.FromIndex(stop.Cell);
                // orange up to a busload, red when more wait than one bus can take
                Bar(new Vector3((c.X + 0.5f) * Grid.CellMeters, 0, (c.Y + 0.5f) * Grid.CellMeters), 9, BarTop * stop.Waiting / busiest, stop.Waiting > BusNetwork.Capacity ? CrowdBar : BusBar);
            }
        }
        if (key == "police.live") foreach (var c in w.Crimes) Mark(c.Cell);
        if (key == "fire.live") foreach (var f in w.Fires) Mark(f.Cell);
        if (key == "health.live") foreach (var c in w.Calls) Mark(c.Cell);

        void Cover(int i, Building? b, float cover, BuildingKind station, bool counts, bool missed)
        {
            if (b is not null && b.Kind == station) Put(i, strong, 1);
            else if (cover > 0) Put(i, tint.Lightened(0.35f).Lerp(tint, cover), counts ? 1 : 0.4f);
            else if (counts && missed) Put(i, Bad, 1);
        }
    }

    private void Figures(SimWorld w)
    {
        void Add(string icon, string key, string value) => Stats.Add((icon, key, value));
        void Unschooled() { if (w.NeedsServices) Add("school1", "stat.unschooled", w.Unschooled.ToString("#,0")); }
        static string Pct(float v) => $"{v * 100:0}%";
        // the plants leave out whoever they cannot supply any more, but it is asked of them all the same
        void Usage(string icon, BuildingKind plant, int spare, Func<Building, bool> served, Func<int, bool> reaches)
        {
            var (capacity, unmet) = (0, 0);
            foreach (var b in w.Buildings)
            {
                if (b is null) continue;
                if (b.Kind == plant) capacity += Specs.UtilityCapacity;
                else if (!served(b) && b.AccessCell >= 0 && reaches(b.AccessCell)) unmet += UtilitySpecs.Load(b.Kind, b.Zone, b.Industry, b.Level, b.Abandoned);
            }
            Load = new(capacity - spare + unmet, capacity);
            Add(icon, "stat.usage", $"{Load.Used:#,0} / {capacity:#,0}");
        }
        static string Seats(SchoolCount s) => $"{s.Studying:#,0}／{s.Seats:#,0}";
        static string Minutes(float v) => v > 0 ? $"{v:0} {L10n.T("minutes")}" : "–";
        switch (Current)
        {
            case Domain.Roads:
                Add("car", "stat.cars", w.Traffic.UnderWay.ToString("#,0"));
                Add("oneway", "stat.through", w.ThroughToday.ToString("#,0"));
                break;
            case Domain.Homes or Domain.Shops:
            {
                var zone = Current == Domain.Homes ? ZoneType.Residential : ZoneType.Commercial;
                Array.Clear(UseCells);
                Array.Clear(LevelCounts);
                for (var i = 0; i < Grid.CellCount; i++)
                    if (w.Zones[i] != ZoneType.None) UseCells[Palette.UseRow(w.Zones[i], w.LowDensity[i], w.Industry[i])]++;
                foreach (var b in w.Buildings)
                    if (b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone == zone) LevelCounts[b.Level - 1]++;
                if (zone == ZoneType.Residential) Add("zoneR", "stat.demandR", Pct(w.DemandR));
                else
                {
                    Add("zoneC", "stat.demandCorner", Pct(w.DemandCorner));
                    Add("zoneC", "stat.demandC", Pct(w.DemandC));
                }
                break;
            }
            case Domain.Industry:
                IndustryFigures.Read(w, Industry);
                Add("zoneI", "stat.demandI", Pct(w.DemandI));
                Add("car", "stat.outsiders", $"{w.ExternalWorkers:N0} / {w.OutsiderLimit:N0}");
                break;
            case Domain.Power:
                Usage("power", BuildingKind.PowerPlant, w.PowerSpare, b => b.Powered, w.PowerReaches);
                break;
            case Domain.Water:
                Usage("water", BuildingKind.WaterPump, w.WaterSpare, b => b.Watered, w.WaterReaches);
                break;
            case Domain.Sewage:
                Usage("sewage", BuildingKind.SewagePlant, w.SewerSpare, b => b.Sewered, w.SewerReaches);
                break;
            case Domain.Garbage:
            {
                var (piles, all) = (0, 0);
                foreach (var b in w.Buildings)
                {
                    if (b is not { Kind: BuildingKind.Zoned, Abandoned: false }) continue;
                    all++;
                    if (b.TrashPile) piles++;
                }
                Load = new(piles, all);
                Add("garbage", "stat.piles", $"{piles:#,0} / {all:#,0}");
                Add("car", "stat.trucks", w.GarbageTrucksOut.ToString());
                break;
            }
            case Domain.Education:
                Add("university", "stat.edu", Pct(w.Education));
                Add("school1", "stat.seats1", Seats(w.SchoolCount(Schooling.Elementary)));
                Add("school2", "stat.seats2", Seats(w.SchoolCount(Schooling.HighSchool)));
                Add("university", "stat.seats3", Seats(w.SchoolCount(Schooling.University)));
                Add("clock", "stat.seatQueue", ByStage(s => s.Waiting));
                Add("cross", "stat.outOfReach", ByStage(s => s.OutOfReach));
                string ByStage(Func<SchoolCount, int> of) => string.Join("／", new[] { Schooling.Elementary, Schooling.HighSchool, Schooling.University }.Select(stage => of(w.SchoolCount(stage)).ToString("#,0")));
                break;
            case Domain.Parks:
            {
                var visitors = 0;
                foreach (var b in w.Buildings)
                    if (b is not null && Specs.IsPark(b.Kind)) visitors += b.VisitorsYesterday;
                Add("people", "stat.visitors", visitors.ToString("#,0"));
                Add("parkL", "stat.outShare", Pct(w.OutShare));
                Add("car", "stat.visitorCars", w.VisitorCarsOut.ToString());
                break;
            }
            case Domain.Police:
                Add("police", "stat.crime", Pct(w.CrimeRate));
                Add("crime", "stat.crimesToday", w.CrimesToday.ToString("#,0"));
                Add("police", "stat.caught", w.CaughtToday.ToString("#,0"));
                Add("car", "stat.patrols", w.PatrolCarsOut.ToString());
                Add("police", "stat.cover", Pct(w.PoliceCover));
                Unschooled();
                break;
            case Domain.Fire:
                Add("fire", "stat.firesToday", w.FiresToday.ToString("#,0"));
                Add("water", "stat.firesOut", w.FiresOutToday.ToString("#,0"));
                Add("abandoned", "stat.burned", w.BurnedToday.ToString("#,0"));
                Add("clock", "stat.response", Minutes(w.FireResponseToday > 0 ? w.FireResponseToday : w.FireResponseYesterday));
                Add("car", "stat.engines", w.FireEnginesOut.ToString());
                Add("fire", "stat.cover", Pct(w.FireCover));
                Unschooled();
                break;
            case Domain.Health:
                Add("clinic", "stat.health", Pct(w.HealthRate));
                Add("people", "stat.callsToday", w.CallsToday.ToString("#,0"));
                Add("clinic", "stat.treated", w.TreatedToday.ToString("#,0"));
                Add("cross", "stat.missed", w.MissedToday.ToString("#,0"));
                Add("clock", "stat.response", Minutes(w.AmbulanceResponseToday > 0 ? w.AmbulanceResponseToday : w.AmbulanceResponseYesterday));
                Add("car", "stat.ambulances", w.AmbulancesOut.ToString());
                Add("clinic", "stat.cover", Pct(w.ClinicCover));
                Unschooled();
                break;
            case Domain.Metro:
                Add("metro", "stat.riders", w.Metro.RidersToday.ToString("#,0"));
                Add("people", "stat.waiting", w.Metro.WaitingTotal.ToString("#,0"));
                Add("metroLine", "stat.lines", w.Metro.Lines.Count.ToString());
                Add("metro", "stat.trains", w.Metro.TotalTrains.ToString());
                break;
            case Domain.Parking:
            {
                int spaces = 0, taken = 0, missing = 0;
                foreach (var b in w.Buildings)
                {
                    if (b is null) continue;
                    missing += w.SpacesShort(b.Id);
                    if (Specs.IsCarPark(b.Kind) && w.ParkingOf(b.Id) is var lot) (spaces, taken) = (spaces + lot.Spaces, taken + lot.Taken);
                }
                Add("parking", "stat.spaces", $"{taken:#,0} / {spaces:#,0}");
                Add("car", "stat.spacesShort", missing.ToString("#,0"));
                break;
            }
            case Domain.Events:
                if (w.Crowd.Running is not null) Add("people", "stat.event.in", $"{w.Crowd.Admitted:#,0} / {w.Crowd.Planned:#,0}");
                Add("event", "stat.event.booked", w.Bookings.Booked.Count.ToString());
                Add("coin", "stat.event.takings", w.Budget.LastEvents.ToString("#,0"));
                break;
            case Domain.Bus:
            {
                Add("bus", "stat.riders", w.Buses.RidersToday.ToString("#,0"));
                var waiting = 0;
                foreach (var stop in w.Buses.Stops.Values) waiting += stop.Waiting;
                Add("people", "stat.waiting", waiting.ToString("#,0"));
                Add("bus", "stat.buses", w.Buses.TotalBuses.ToString());
                break;
            }
            case Domain.Money:
            {
                long homes = 0, shops = 0, firms = 0, places = 0;
                foreach (var b in w.Buildings)
                {
                    if (b is null) continue;
                    if (b.Kind != BuildingKind.Zoned) places += Specs.UtilityUpkeep(b.Kind, w.UpkeepFactor);
                    else if (b.Zone == ZoneType.Residential) homes += b.TaxPaid;
                    else if (b.Zone == ZoneType.Commercial) shops += b.TaxPaid;
                    else firms += b.TaxPaid;
                }
                Add("zoneR", "stat.taxHomes", homes.ToString("#,0"));
                Add("zoneC", "stat.taxShops", shops.ToString("#,0"));
                Add("zoneI", "stat.taxFirms", firms.ToString("#,0"));
                if (w.Budget.LastExports > 0) Add("truck", "stat.exports", w.Budget.LastExports.ToString("#,0"));
                if (w.Budget.LastParking > 0) Add("parking", "stat.parkingFees", w.Budget.LastParking.ToString("#,0"));
                if (w.Budget.LastOutsideTrade > 0) Add("bag", "stat.outsideTrade", w.Budget.LastOutsideTrade.ToString("#,0"));
                Add("power", "stat.places", places.ToString("#,0"));
                Add("people", "stat.upkeepFactor", $"×{w.UpkeepBySize:0.0}");
                Add("clock", "stat.inflation", $"+{(w.Inflation - 1) * 100:0}%");
                if (w.NeedsServices) Add("crime", "stat.crimeLoss", w.CrimeLossYesterday.ToString("−#,0;;0"));
                if (w.UnsavedLossYesterday > 0) Add("clinic", "stat.unsavedLoss", w.UnsavedLossYesterday.ToString("−#,0"));
                if (w.ProtestLossYesterday > 0) Add("protest", "stat.protestLoss", w.ProtestLossYesterday.ToString("−#,0"));
                break;
            }
            case Domain.People:
            {
                var open = 0;
                foreach (var b in w.Buildings)
                {
                    if (b is not { Kind: BuildingKind.Zoned, Abandoned: false }) continue;
                    if (b.Zone != ZoneType.Residential) open += b.Capacity - b.Occupants;
                }
                Add("people", "stat.people", w.Population.ToString("#,0"));
                Add("job", "stat.employed", w.Employed.ToString("#,0"));
                Add("idleLand", "stat.jobless", w.Unemployed.ToString("#,0"));
                Add("empty", "stat.open", open.ToString("#,0"));
                Add("clock", "stat.commute", Minutes(w.AverageCommute));
                Add("metro", "stat.metroRiders", w.Metro.RidersToday.ToString("#,0"));
                Add("bus", "stat.busRiders", w.Buses.RidersToday.ToString("#,0"));
                break;
            }
        }
    }
}
