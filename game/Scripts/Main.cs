using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main : Node3D
{
    public SimHost Host { get; private set; } = null!;
    public CameraRig Rig { get; private set; } = null!;
    public Domains Domains { get; private set; } = null!;
    public ToolController Tools { get; private set; } = null!;

    private DayNight _dayNight = null!;
    private RoadRenderer _roads = null!;
    private SignalRenderer _signals = null!;
    private ArterialRenderer _arterials = null!;
    private BuildingRenderer _buildings = null!;
    internal bool PanelAt(Vector2 at) => _hud.Covers(at);
    internal void Explain(Vector2 at) => _hud.Explain(at);
    internal void Unexplain(bool pressed) => _hud.Unexplain(pressed);
    internal Vector3 TopOf(HudData.BuildingInfo b) => _buildings.TopOf(b.Id, b.Kind, b.Cell, b.Size);

    internal Node3D Portrait(IndustryKind kind, byte level, int seed) => _buildings.Portrait(kind, level, seed);
    private CivicRenderer _civic = null!;
    private FairRenderer _fair = null!;
    private MarketRenderer _market = null!;
    private PortRenderer _ports = null!;
    private Bubbles _bubbles = null!;
    private ProtestRenderer _protest = null!;
    private FireRenderer _fires = null!;
    /// <summary>The vehicles near the middle of the view that hurry somewhere, and how loud each is.</summary>
    private readonly List<Siren> _sirens = new();
    private MeshInstance3D _frame = null!;
    private ShaderMaterial _frameMat = null!;
    private VehicleRenderer _vehicles = null!;
    private PedestrianRenderer _walkers = null!;
    private CommuteRenderer _commute = null!;
    private Scenery _scenery = null!;
    private MetroRenderer _metro = null!;
    private Underground _underground = null!;
    private BusRenderer _bus = null!;
    private CarParkRenderer _carParks = null!;
    private TerrainRenderer _terrain = null!;
    private AudioDirector _audio = null!;
    private long _lastMoney;
    private int _lastDay = -1;
    private Hud _hud = null!;
    private TouchInput? _touch;

    private readonly List<VehicleView> _views = new();
    private readonly HudData _data = new();
    private Int2? _selected;
    private int _selectedLine = -1, _selectedMetro = -1;
    private double _sceneryTimer;
    private GameSpeed _lastRunningSpeed = GameSpeed.Normal;
    private SimWorld? _shownWorld;
    private string _frameSplit = "";
    private bool _probing;

    public SaveSlots Saves { get; private set; } = null!;
    private bool _saving;

    public override void _Ready()
    {
        TouchMode.Apply(GetWindow());
        Settings.Load();
        Saves = new SaveSlots(ProjectSettings.GlobalizePath("user://saves"));
        Saves.Adopt(ProjectSettings.GlobalizePath("user://city.json"));
        Rig = Add(new CameraRig());
        if (Web.On) Add(new WebGestures());
        _dayNight = Add(new DayNight());
        _scenery = Add(new Scenery());
        _roads = Add(new RoadRenderer());
        _signals = Add(new SignalRenderer());
        _arterials = Add(new ArterialRenderer());
        _buildings = Add(new BuildingRenderer());
        _civic = Add(new CivicRenderer());
        _fair = Add(new FairRenderer());
        _market = Add(new MarketRenderer());
        _ports = Add(new PortRenderer());
        _bubbles = Add(new Bubbles());
        _protest = Add(new ProtestRenderer());
        _fires = Add(new FireRenderer());
        _frameMat = Shaders.Make(Fx.Frame);
        _frameMat.RenderPriority = 10;
        _frame = Add(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = Vector2.One, Material = _frameMat },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        });
        _vehicles = Add(new VehicleRenderer());
        _walkers = Add(new PedestrianRenderer());
        _commute = Add(new CommuteRenderer());
        _metro = Add(new MetroRenderer());
        _underground = Add(new Underground());
        _bus = Add(new BusRenderer());
        _carParks = Add(new CarParkRenderer());
        _terrain = Add(new TerrainRenderer());
        _audio = Add(new AudioDirector());
        _audio.SetVolume(Settings.Loudness);
        Settings.Changed += OnSettingsChanged;
        Tools = Add(new ToolController());
        Domains = Add(new Domains());
        (Domains.Commute, Domains.Building, Domains.CarParks) = (_commute.Watch, _commute.Building, _carParks);
        _hud = Add(new Hud());
        if (TouchMode.On)
        {
            _touch = Add(new TouchInput());
            // the back gesture steps back in the game; at the end of it nothing happens
            GetTree().QuitOnGoBack = false;
        }
        // picking a tool opens its domain map; the map stays on the view last chosen while tools of that domain change
        Tools.ToolChanged += _ =>
        {
            var d = Tools.Browsing;
            var view = d == Domains.Current ? Domains.ViewIndex : -1;
            // a mall wants to know where the customers are, a corner shop where homes lie
            var footfall = Array.FindIndex(Domains.Views[Domain.Shops], v => v.Key == "shops.footfall");
            if (Tools.Tool == Tool.ZoneC) view = !Tools.LowDensity ? footfall : view == footfall ? -1 : view;
            // a university wants to know where the firms are that gain from one nearby
            var campus = Array.FindIndex(Domains.Views[Domain.Education], v => v.Key == "edu.campus");
            if (d == Domain.Education) view = Tools.Tool == Tool.University ? campus : view == campus ? -1 : view;
            Domains.Set(d, view);
        };
        Domains.Changed += ApplyDomain;
        Tools.ToolChanged += _hud.OnToolChanged;
        Tools.ToolChanged += _ => ClearSelection();
        Tools.Inspected += OnInspect;
        Tools.ToolChanged += _ => _audio.Play(Sfx.Click);
        Tools.DensityChanged += _ => _audio.Play(Sfx.Click);
        Tools.Committed += t => _audio.Play(t switch
        {
            Tool.Bulldoze => Sfx.Bulldoze,
            Tool.ZoneR or Tool.ZoneC or Tool.IndM or Tool.IndL or Tool.IndE or Tool.IndH or Tool.CopyZones => Sfx.Zone,
            Tool.BusLine or Tool.MetroLine => Sfx.Transit,
            _ => Sfx.Click,
        });

        // most of the checks are older than the choice at the last stage, and build a metro in a new town; never in the game that players get
        SimWorld.MetroFromTheStart = OS.IsDebugBuild() && OS.GetCmdlineUserArgs() is var checks && checks.Any(a => a.StartsWith("--") && a.Contains('=')) && !checks.Any(a => a.StartsWith("--last-stage=") || a.StartsWith("--signature="));
        Host = new SimHost(SimWorld.CreateNew(Seed())) { Speed = GameSpeed.Paused, OnError = e => GD.PushError($"sim: {e}") };
        Host.Start();

        // nothing has changed yet, but the plain view has its own rules too
        ApplyDomain();

        var args = OS.GetCmdlineUserArgs();
        _autosaves = args.Length == 0;
        GetTree().AutoAcceptQuit = false;
        if (Array.Exists(args, a => a == "--demo")) { _hud.HideStart(); NewCity(true); }
        var shot = Array.Find(args, a => a.StartsWith("--shot="));
        if (shot is not null) _ = Autopilot(shot["--shot=".Length..]);
        var ux = Array.Find(args, a => a.StartsWith("--ux="));
        if (ux is not null) _ = UxTour(ux["--ux=".Length..]);
        var gallery = Array.Find(args, a => a.StartsWith("--models="));
        if (gallery is not null) _ = Gallery(gallery["--models=".Length..]);
        if (Array.IndexOf(args, "--fps") >= 0) _ = FpsProbe();
        var maps = Array.Find(args, a => a.StartsWith("--maps="));
        if (maps is not null) _ = MapShots(maps["--maps=".Length..]);
        var walkers = Array.Find(args, a => a.StartsWith("--walkers="));
        if (walkers is not null) _ = WalkerShots(walkers["--walkers=".Length..]);
        var parkRide = Array.Find(args, a => a.StartsWith("--park-ride="));
        if (parkRide is not null) _ = ParkRideShots(parkRide["--park-ride=".Length..]);
        var commutes = Array.Find(args, a => a.StartsWith("--commutes="));
        if (commutes is not null) _ = CommuteShots(commutes["--commutes=".Length..]);
        var buildingMap = Array.Find(args, a => a.StartsWith("--building-map="));
        if (buildingMap is not null) _ = BuildingMapShots(buildingMap["--building-map=".Length..]);
        var booking = Array.Find(args, a => a.StartsWith("--booking="));
        if (booking is not null) _ = BookingShots(booking["--booking=".Length..]);
        var looks = Array.Find(args, a => a.StartsWith("--looks="));
        if (looks is not null) _ = Looks(looks["--looks=".Length..]);
        var bright = Array.Find(args, a => a.StartsWith("--bright="));
        if (bright is not null) _ = BrightShots(bright["--bright=".Length..]);
        var evening = Array.Find(args, a => a.StartsWith("--evening="));
        if (evening is not null) _ = EveningShots(evening["--evening=".Length..]);
        var malls = Array.Find(args, a => a.StartsWith("--malls="));
        if (malls is not null) _ = CommerceShots(malls["--malls=".Length..], false);
        var fronts = Array.Find(args, a => a.StartsWith("--storefronts="));
        if (fronts is not null) _ = CommerceShots(fronts["--storefronts=".Length..], true);
        var wants = Array.Find(args, a => a.StartsWith("--wants="));
        if (wants is not null) _ = WantsShots(wants["--wants=".Length..]);
        var saves = Array.Find(args, a => a.StartsWith("--saves="));
        if (saves is not null) _ = SaveShots(saves["--saves=".Length..]);
        var autosaves = Array.Find(args, a => a.StartsWith("--autosaves="));
        if (autosaves is not null) _ = AutosaveShots(autosaves["--autosaves=".Length..]);
        var start = Array.Find(args, a => a.StartsWith("--start="));
        if (start is not null) _ = StartShots(start["--start=".Length..]);
        var wall = Array.Find(args, a => a.StartsWith("--save-wall="));
        if (wall is not null) _ = SaveWallShots(wall["--save-wall=".Length..]);
        var panels = Array.Find(args, a => a.StartsWith("--panels="));
        if (panels is not null) _ = PanelShots(panels["--panels=".Length..]);
        var care = Array.Find(args, a => a.StartsWith("--care="));
        var fields = Array.Find(args, a => a.StartsWith("--fields="));
        var bustle = Array.Find(args, a => a.StartsWith("--bustle="));
        if (bustle is not null) _ = BustleShots(bustle["--bustle=".Length..]);
        if (care is not null) _ = CareShots(care["--care=".Length..]);
        if (fields is not null) _ = FieldShots(fields["--fields=".Length..], false);
        var words = Array.Find(args, a => a.StartsWith("--field-words="));
        if (words is not null) _ = FieldShots(words["--field-words=".Length..], true);
        var onePanel = Array.Find(args, a => a.StartsWith("--one-panel="));
        if (onePanel is not null) _ = PanelSteps(onePanel["--one-panel=".Length..]);
        var pictures = Array.Find(args, a => a.StartsWith("--start-pictures="));
        if (pictures is not null) _ = StartPictures(pictures["--start-pictures=".Length..]);
        var shops = Array.Find(args, a => a.StartsWith("--shops="));
        if (shops is not null) _ = ShopShots(shops["--shops=".Length..]);
        var goals = Array.Find(args, a => a.StartsWith("--milestones="));
        if (goals is not null) _ = MilestoneShots(goals["--milestones=".Length..]);
        var last = Array.Find(args, a => a.StartsWith("--last-stage="));
        if (last is not null) _ = LastStageShots(last["--last-stage=".Length..]);
        var landmark = Array.Find(args, a => a.StartsWith("--signature="));
        if (Array.Find(args, a => a.StartsWith("--markets=")) is { } markets) _ = MarketShots(markets["--markets=".Length..]);
        if (Array.Find(args, a => a.StartsWith("--ports=")) is { } ports) _ = PortShots(ports["--ports=".Length..]);
        if (landmark is not null) _ = SignatureShots(landmark["--signature=".Length..]);
        var towers = Array.Find(args, a => a.StartsWith("--towers="));
        if (towers is not null) _ = TowerShots(towers["--towers=".Length..]);
        var jump = Array.Find(args, a => a.StartsWith("--jump="));
        if (jump is not null) _ = JumpShots(jump["--jump=".Length..]);
        var ramps = Array.Find(args, a => a.StartsWith("--interchange="));
        if (ramps is not null) _ = InterchangeShots(ramps["--interchange=".Length..]);
        var elevated = Array.Find(args, a => a.StartsWith("--elevated="));
        if (elevated is not null) _ = ElevatedShots(elevated["--elevated=".Length..]);
        var lines = Array.Find(args, a => a.StartsWith("--busline="));
        if (lines is not null) _ = BusLineShots(lines["--busline=".Length..]);
        var rounds = Array.Find(args, a => a.StartsWith("--roundabouts="));
        if (rounds is not null) _ = RoundaboutShots(rounds["--roundabouts=".Length..]);
        var undo = Array.Find(args, a => a.StartsWith("--undo="));
        if (undo is not null) _ = UndoShots(undo["--undo=".Length..]);
        var arterial = Array.Find(args, a => a.StartsWith("--arterial="));
        var walkways = Array.Find(args, a => a.StartsWith("--walkways="));
        if (walkways is not null) _ = WalkwayShots(walkways["--walkways=".Length..]);
        if (arterial is not null) _ = ArterialShots(arterial["--arterial=".Length..]);
        var decks = Array.Find(args, a => a.StartsWith("--deck="));
        if (decks is not null) _ = DeckShots(decks["--deck=".Length..]);
        var rules = Array.Find(args, a => a.StartsWith("--rules="));
        if (rules is not null) _ = RuleShots(rules["--rules=".Length..]);
        var touched = Array.Find(args, a => a.StartsWith("--touchpanels="));
        if (touched is not null) _ = TouchPanelShots(touched["--touchpanels=".Length..]);
        if (Array.Find(args, a => a.StartsWith("--touchtest")) is { } part) _ = TouchTest(part.Contains('=') ? part[(part.IndexOf('=') + 1)..] : null);
        var making = Array.Find(args, a => a.StartsWith("--making="));
        if (making is not null) _ = MakingShots(making["--making=".Length..]);
        var linking = Array.Find(args, a => a.StartsWith("--linking="));
        if (linking is not null) _ = LinkingShots(linking["--linking=".Length..]);
        var pulling = Array.Find(args, a => a.StartsWith("--pulling="));
        if (pulling is not null) _ = PullingShots(pulling["--pulling=".Length..]);
        var fires = Array.Find(args, a => a.StartsWith("--fires="));
        if (fires is not null) _ = FireShots(fires["--fires=".Length..]);
        var protest = Array.Find(args, a => a.StartsWith("--protest="));
        if (protest is not null) _ = ProtestShots(protest["--protest=".Length..]);
        var derelict = Array.Find(args, a => a.StartsWith("--derelict="));
        if (derelict is not null) _ = DerelictShots(derelict["--derelict=".Length..]);
        var advice = Array.Find(args, a => a.StartsWith("--advisers="));
        if (advice is not null) _ = AdviserShots(advice["--advisers=".Length..]);
        var parking = Array.Find(args, a => a.StartsWith("--parking="));
        if (parking is not null) _ = ParkingShots(parking["--parking=".Length..]);
        var outsiders = Array.Find(args, a => a.StartsWith("--outsiders="));
        if (outsiders is not null) _ = OutsiderShots(outsiders["--outsiders=".Length..]);
        var doors = Array.Find(args, a => a.StartsWith("--doors="));
        if (doors is not null) _ = DoorShots(doors["--doors=".Length..]);
        var gates = Array.Find(args, a => a.StartsWith("--gates="));
        if (gates is not null) _ = GateShots(gates["--gates=".Length..]);
        var coach = Array.Find(args, a => a.StartsWith("--coach="));
        if (coach is not null) _ = CoachShots(coach["--coach=".Length..]);
        var copy = Array.Find(args, a => a.StartsWith("--copytest="));
        if (copy is not null) _ = CopyOnly(copy["--copytest=".Length..]);
        var play = Array.Find(args, a => a.StartsWith("--playtest="));
        if (play is not null) _ = Playtest(play["--playtest=".Length..]);
    }

    private T Add<T>(T node) where T : Node
    {
        AddChild(node);
        return node;
    }

    private static int Seed() => (int)(Time.GetUnixTimeFromSystem() % int.MaxValue);

    private void OnSettingsChanged() => _audio.SetVolume(Settings.Loudness);

    public override void _ExitTree()
    {
        Settings.Changed -= OnSettingsChanged;
        Host.Stop();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) Quit();
        if (what == NotificationWMGoBackRequest) _hud.Back();
        if (what == NotificationApplicationPaused) PutAside();
    }

    public void SetSpeed(GameSpeed s)
    {
        Host.Speed = s;
        if (s != GameSpeed.Paused) _lastRunningSpeed = s;
        _hud.SetSpeedButton(s);
    }

    public async void NewCity(bool demo) => await Leave(() =>
    {
        SimWorld w;
        if (demo)
        {
            w = DemoCity.Create(Seed());
            w.Prebuild(40);
        }
        else w = SimWorld.CreateNew(Seed());
        Enter(w, demo);
    });

    public async void PlayDemo(DemoSize size) => await Leave(() => Enter(DemoSave.Load(size), built: true));

    /// <param name="built">Whether there is a town to look at, not just the way in from the highway.</param>
    private void Enter(SimWorld w, bool built)
    {
        Host.Replace(w);
        BeginAutosaves(bare: !built);
        _hud.HideStart();
        LeaveCity();
        Rig.Target = built ? new Vector3(34 * Grid.CellMeters, 0, 80 * Grid.CellMeters) : new Vector3(13 * Grid.CellMeters, 0, 80 * Grid.CellMeters);
        Rig.Distance = built ? 900 : 520;
        SetSpeed(GameSpeed.Normal);
    }

    /// <summary>Adds a save, with a picture of the city as it looks without the panels.</summary>
    public async void SaveCity()
    {
        if (_saving) return;
        _saving = true;
        try
        {
            _hud.Visible = false;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var img = GetViewport().GetTexture().GetImage();
            _hud.Visible = true;
            img.Resize(PictureWidth, Math.Max(1, PictureWidth * img.GetHeight() / img.GetWidth()), Image.Interpolation.Bilinear);
            var png = img.SavePngToBuffer();
            Host.ReadLocked(w =>
            {
                Saves.Add(w, Web.Now, png);
                _autosave.Saved(w.Clock.Tick, Host.Orders);
            });
            Web.KeepFiles();
            _hud.Saved();
        }
        catch (Exception e)
        {
            GD.PushError($"save failed: {e.Message}");
        }
        finally
        {
            _hud.Visible = true;
            _saving = false;
        }
    }

    /// <summary>Plays the save <paramref name="id"/>, or the newest the player made, or else the newest of all; with none at all a paused game starts a fresh city.</summary>
    public async void LoadCity(string? id = null)
    {
        if (id is null && Saves.List() is var list) id = (list.Find(s => !s.Auto) ?? list.FirstOrDefault())?.Id;
        if (id is null)
        {
            if (Host.Speed == GameSpeed.Paused) NewCity(false);
            return;
        }
        try
        {
            // read before the city is left, which may push the oldest autosave out
            var w = Saves.Load(id);
            await Leave(() =>
            {
                Host.Replace(w);
                BeginAutosaves(bare: false);
                _hud.HideStart();
                LeaveCity();
                SetSpeed(GameSpeed.Normal);
            });
        }
        catch (Exception e)
        {
            GD.PushError($"load failed: {e.Message}");
        }
    }

    /// <summary>Another city took the place of the last one: nothing selected, asked or half drawn there applies here.</summary>
    private void LeaveCity()
    {
        ClearSelection();
        _hud.DropQuestions();
        Tools.SetTool(Tool.Inspect);
    }

    /// <summary>Opens the card of whatever stands on the cell.</summary>
    internal void Select(Int2 cell)
    {
        ClearSelection();
        _selected = cell;
    }

    /// <summary>The map of the selected building alone, a derelict one on what drove everybody out; the building stays selected and the camera where it is.</summary>
    internal void ShowBuildingMap()
    {
        if (_data.Selected is not { Views.Length: > 0 } s) return;
        var why = SimWorld.ViewFor(s.Exit);
        _mapped = s.Id;
        Domains.SetBuilding(s.Views, s.Zone == ZoneType.Residential, s.Abandoned && Array.IndexOf(s.Views, why) >= 0 ? why : s.Views[0]);
    }

    private int _mapped = -1;

    /// <summary>The map of one building goes along with what is selected, and closes when that is no building of its kind.</summary>
    private void KeepBuildingMap()
    {
        if (Domains.Current != Domain.Building) return;
        if (_selected is null || _data.Selected is not { Views.Length: > 0 } s) Domains.Set(Domain.None);
        else if (s.Id != _mapped)
        {
            _mapped = s.Id;
            var view = (TripView)Domains.ViewIndex;
            Domains.SetBuilding(s.Views, s.Zone == ZoneType.Residential, Array.IndexOf(s.Views, view) >= 0 ? view : s.Views[0]);
        }
    }

    internal void ClearSelection()
    {
        _selected = null;
        _selectedLine = -1;
        _selectedMetro = -1;
    }

    public void DeleteLine(int id, bool metro = false)
    {
        if (id < 0) return;
        if (metro)
        {
            long worth = 0;
            Host.ReadLocked(w => worth = w.MetroLineWorth(id));
            Ask("ask.metroLine", string.Format(L10n.T("ask.metroLine.d"), worth.ToString("#,0")), () =>
            {
                Host.Enqueue(new DeleteMetroLine(id));
                ClearSelection();
            });
            return;
        }
        Host.Enqueue(new DeleteBusLine(id));
        ClearSelection();
    }

    /// <summary>The hop of a metro line drawn over a cell: of the selected line, if it runs there.</summary>
    public (int Line, int Hop)? MetroHopAt(Int2 cell) =>
        _metro.Visible ? _metro.HopAt(new Vector3((cell.X + 0.5f) * Grid.CellMeters, 0, (cell.Y + 0.5f) * Grid.CellMeters), _selectedMetro) : null;

    private void OnInspect(Int2 cell)
    {
        if (_bubbles.ProtestUnder(GetViewport().GetMousePosition(), Rig.Camera) is { } crowd)
        {
            Rig.Target = crowd with { Y = 0 };
            Rig.Distance = Math.Min(Rig.Distance, 220);
            return;
        }
        var road = -1;
        var building = false;
        var land = false;
        var line = -1;
        var previousLine = _selectedLine;
        // a metro line: click its band or one of its stations (again for the next line through the same spot)
        var rail = _metro.LineAt(new Vector3((cell.X + 0.5f) * Grid.CellMeters, 0, (cell.Y + 0.5f) * Grid.CellMeters), _selectedMetro);
        Host.ReadLocked(w =>
        {
            if (w.Roads.IsRoad(cell)) road = Grid.Index(cell);
            else building = w.BuildingOn(cell) is not null;
            land = !building && road < 0 && !w.Water[Grid.Index(cell)];
            // where the tunnels are not drawn, only a station leads to its line
            if (!_metro.Visible && w.BuildingOn(cell) is not { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal }) rail = -1;
            // a bus line: click its route, one of its buses, or (generously) right beside one of its stops
            if (road >= 0) line = _bus.LineAt(road, previousLine);
            // a coach terminal always has a stop beside it, and is meant itself
            for (var d = 0; d < 4 && line < 0 && w.BuildingOn(cell) is not { Kind: BuildingKind.CoachTerminal }; d++)
            {
                var n = Grid.Neighbor(Grid.Index(cell), d);
                if (n >= 0 && w.Buses.Stops.ContainsKey(n)) line = _bus.LineAt(n, previousLine);
            }
        });
        // the card of a line goes with the maps that draw lines; on any other a station is a building like all the rest
        if (Domains.Current is not (Domain.None or Domain.Metro or Domain.Bus))
        {
            rail = -1;
            if (line >= 0) Tools.SetTool(Tool.Inspect);
        }
        ClearSelection();
        if (building || land || line >= 0 || rail >= 0) _hud.ShutPanels();
        _selectedLine = line;
        if (line >= 0) return;
        _selectedMetro = rail;
        // only what stands there has a card; a click on empty land just puts away what was open
        if (building) _selected = cell;
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (k.Keycode == Key.Escape && !Asking && _hud.ShutPanels())
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_hud.Covered)
        {
            if (k.Keycode != Key.Escape) return;
            _hud.LeaveSaves();
            // or the tool in hand would be put down as well
            GetViewport().SetInputAsHandled();
            return;
        }
        switch (k.Keycode)
        {
            case Key.Space: SetSpeed(Host.Speed == GameSpeed.Paused ? _lastRunningSpeed : GameSpeed.Paused); break;
            case Key.Key1: SetSpeed(GameSpeed.Normal); break;
            case Key.Key2: SetSpeed(GameSpeed.Fast); break;
            case Key.Key3: SetSpeed(GameSpeed.Fastest); break;
            case Key.F5: SaveCity(); break;
            case Key.F9: LoadCity(); break;
            case Key.Z when k.IsCommandOrControlPressed(): Tools.StepBack(); break;
        }
    }

    private bool _jumped;

    public override void _Process(double delta)
    {
        if (Web.On) Host.Pump(delta);
        // time is jumping behind the curtain: the city is drawn again once it has arrived
        if (Host.SkipProgress is not null)
        {
            _jumped = true;
            return;
        }
        double hour = 6;
        long tick = 0;
        _sceneryTimer -= delta;
        var refreshScenery = _sceneryTimer <= 0;
        if (refreshScenery) _sceneryTimer = 0.5;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        double tLock = 0, tSync = 0;
        float nearWater = 0, built = 0;
        Host.ReadLocked(w =>
        {
            tLock = sw.Elapsed.TotalMilliseconds;
            if (!ReferenceEquals(w, _shownWorld))
            {
                // a new or loaded city may reuse version numbers of the previous one
                _shownWorld = w;
                _roads.Invalidate();
                _signals.Invalidate();
                _arterials.Invalidate();
                _buildings.Invalidate();
                _civic.Invalidate();
                _carParks.Invalidate();
                _bubbles.Invalidate();
                Domains.Invalidate();
            }
            w.Traffic.FixedSignals = Settings.Signals;
            _roads.Overlay = Domains.Active is { Traffic: true };
            _roads.Sync(w);
            _signals.Sync(w);
            _signals.Visible = Settings.Signals && _roads.Visible && (!Domains.ClayOn || _roads.Overlay);
            _arterials.Visible = _roads.Visible && Domains.Current == Domain.Roads;
            _arterials.Sync(w);
            _buildings.Sync(w);
            _civic.Sync(w);
            _fair.Sync(w);
            _market.Sync(w);
            _ports.Sync(w);
            _bubbles.Sync(w, Rig.Distance, _buildings.TopOf);
            _protest.Sync(w);
            _fires.Sync(w, _buildings.TopOf);
            if (_selectedMetro >= 0 && w.Metro.Line(_selectedMetro) is null) _selectedMetro = -1;
            _metro.SelectedLine = Tools.Tool == Tool.Station && Tools.Lit >= 0 ? Tools.Lit : _selectedMetro;
            // tunnels are out of the way on the maps of other fields, and in the plain view unless something is built on them
            _metro.Visible = Domains.Current == Domain.Metro && (Domains.ClayOn || Tools.Tool is Tool.Station or Tool.MetroLine);
            Tools.SyncLines(w);
            _metro.Sync(w, Tools.PendingMetro, Tools.NextStop, Tools.Extending, Tools.PendingVersion, Tools.Tool == Tool.MetroLine, Tools.Tool == Tool.Station || Tools.Pulling is not null ? Tools.Link : null, Tools.Pulling?.Line ?? Tools.LinkTo, Tools.Link is null ? null : Tools.Pulling);
            _underground.Sync(w);
            _terrain.Sync(w);
            (nearWater, built) = Surroundings(w);
            if (_selectedLine >= 0 && w.Buses.Line(_selectedLine) is null) _selectedLine = -1;
            _bus.ShowRoutes = Domains.Active is { Routes: true } || _selectedLine >= 0;
            _bus.SelectedLine = Tools.Tool == Tool.BusStop && Tools.Lit >= 0 ? Tools.Lit : _selectedLine;
            _bus.Doors = Tools.CoachDoors;
            _bus.Terminal = _selected is { } chosen && w.BuildingOn(chosen) is { Kind: BuildingKind.CoachTerminal } terminal ? terminal.Id : -1;
            _bus.Sync(w, Tools.PendingLine, Tools.NextStop, Tools.PendingVersion, Tools.Tool == Tool.BusStop ? Tools.Link : null, Tools.LinkTo);
            _carParks.Marks = !Domains.ClayOn;
            _carParks.Sync(w, _selected is { } pickedAt ? w.BuildingOn(pickedAt)?.Id ?? -1 : -1, Tools.CarParkInHand);
            if (refreshScenery) _scenery.Sync(w);
            w.SnapshotVehicles(_views);
            _commute.Watch.Follow(w, Domains.ShowsCommutes && _selected is { } followedAt ? w.BuildingOn(followedAt)?.Id ?? -1 : -1);
            _commute.Building.Follow(w, Domains.Current == Domain.Building && _selected is { } mappedAt ? w.BuildingOn(mappedAt)?.Id ?? -1 : -1, (TripView)Domains.ViewIndex);
            var followed = _commute.Watch.Centre >= 0 ? _commute.Watch.OnTheWay : null;
            // a map is read by its colours alone
            _walkers.Visible = !Domains.ClayOn || followed is not null;
            _walkers.Sync(w, _views, Rig.Target, Rig.Distance, Host.Speed == GameSpeed.Paused, followed);
            _commute.Sync(w, _views, _walkers.Life);
            Listen(w);
            Domains.Pointer = Tools.Hover;
            Domains.Sync(w, _views, _buildings.TopOf);
            _data.Capture(w, _selected, _selectedLine, _selectedMetro);
            // what was looked at is gone: whatever is built there next does not open by itself
            if (_data.Selected is null) _selected = null;
            tSync = sw.Elapsed.TotalMilliseconds;
            hour = w.Clock.HourOfDay;
            tick = w.Clock.Tick;
        });
        AutosaveAtMidnight(tick);

        var tIn = sw.Elapsed.TotalMilliseconds;
        KeepBuildingMap();
        _vehicles.Draw(_views);
        _walkers.Draw();
        _protest.Shout(Host.Speed == GameSpeed.Paused ? 0 : delta, Rig.Distance);
        var tVeh = sw.Elapsed.TotalMilliseconds;
        // a domain map is read by colour, so it is always shown in daylight
        _dayNight.Apply(Domains.ClayOn ? 12 : Domains.Light ?? hour, Rig.Distance, Domains.Pale);
        // on a map only where it is what the map is about
        _fires.Glow(!Domains.ClayOn || Domains.Active?.Key == "fire.live", Domains.ClayOn ? 0 : _dayNight.Night, Rig.Target);
        _frame.Visible = _data.Selected is not null;
        // one lot glows as a whole: what the bulldozer is over, else the selected building
        var spot = Tools.Spot;
        var spotTint = Tools.ShowsUndo ? new Vector4(1f, 0.8f, 0.25f, 1f) : new Vector4(1f, 0.25f, 0.2f, 1f);
        // but for one whose people's ways are being shown: the map gives it a colour
        if (spot is null && _commute.Watch.Centre < 0 && _commute.Building.Centre < 0 && _data.Selected is { } lit)
        {
            spot = new Rect2(lit.Cell.X * Grid.CellMeters, lit.Cell.Y * Grid.CellMeters, lit.Size * Grid.CellMeters, lit.Size * Grid.CellMeters);
            spotTint = new Vector4(0.55f, 0.95f, 1f, 0.5f);
        }
        if ((spot, spotTint) != (_spot, _spotTint))
        {
            (_spot, _spotTint) = (spot, spotTint);
            var r = spot ?? default;
            // a hair inside the lot, so the street next to it stays dark
            RenderingServer.GlobalShaderParameterSet("spot_rect", new Vector4(r.Position.X + 0.3f, r.Position.Y + 0.3f, r.End.X - 0.3f, r.End.Y - 0.3f));
            RenderingServer.GlobalShaderParameterSet("spot_only", Tools.Spot is null ? 0f : 1f);
            RenderingServer.GlobalShaderParameterSet("spot_tint", spot is null ? Vector4.Zero : spotTint);
        }
        if (_data.Selected is { } sel)
        {
            var side = sel.Size * Grid.CellMeters;
            _frame.Transform = new Transform3D(Basis.Identity.Scaled(new Vector3(side, 1, side)), CivicRenderer.Center(sel.Cell, sel.Size) + new Vector3(0, 0.4f, 0));
            _frameMat.SetShaderParameter("size_m", new Vector2(side, side));
        }
        _hud.Refresh(_data, delta);
        // not a sound for each thing built on the way
        if (_jumped) _data.Events.RemoveAll(e => e != SimEvent.Bankrupt);
        _jumped = false;
        Sounds((float)delta, nearWater, built);
        if (_probing) _frameSplit = $"lock={tLock:0.0} sync={tSync - tLock:0.0} unlock={tIn - tSync:0.0} veh={tVeh - tIn:0.0} rest={sw.Elapsed.TotalMilliseconds - tVeh:0.0}";
    }

    /// <summary>What lies around the point the camera looks at: closeness to the river and how built-up it is (both 0..1).</summary>
    private (float water, float built) Surroundings(SimWorld w)
    {
        const int reach = 7;
        var at = new Int2((int)(Rig.Target.X / Grid.CellMeters), (int)(Rig.Target.Z / Grid.CellMeters));
        var nearest = float.MaxValue;
        var buildings = 0;
        for (var dy = -reach; dy <= reach; dy++)
        for (var dx = -reach; dx <= reach; dx++)
        {
            var c = new Int2(at.X + dx, at.Y + dy);
            if (!Grid.InBounds(c)) continue;
            var i = Grid.Index(c);
            if (w.Water[i]) nearest = Math.Min(nearest, Mathf.Sqrt(dx * dx + dy * dy));
            if (w.BuildingAt[i] >= 0) buildings++;
        }
        return (Mathf.Clamp(1 - nearest / reach, 0, 1), Mathf.Clamp(buildings / 90f, 0, 1));
    }

    /// <summary>The city has got somewhere.</summary>
    internal void Cheer() => _audio.Play(Sfx.Milestone);

    private void Sounds(float delta, float nearWater, float built)
    {
        foreach (var e in _data.Events)
            if (e != SimEvent.Milestone) _audio.Play(e switch
            {
                SimEvent.Built => Sfx.Build,
                SimEvent.NotEnoughMoney => Sfx.NoMoney,
                SimEvent.Bankrupt => Sfx.Bankrupt,
                SimEvent.EventBooked => Sfx.Loan,
                SimEvent.EventOver => Sfx.Cash,
                _ => Sfx.Invalid,
            });
        // a new day that left the city richer than the last one
        if (_data.Day != _lastDay)
        {
            if (_lastDay >= 0 && _data.Day == _lastDay + 1 && _data.Money > _lastMoney) _audio.Play(Sfx.Cash);
            _lastDay = _data.Day;
            _lastMoney = _data.Money;
        }
        var busy = 0;
        foreach (var v in _views)
        {
            float dx = v.X - Rig.Target.X, dz = v.Z - Rig.Target.Z;
            if (dx * dx + dz * dz < 350 * 350) busy++;
        }
        var height = Mathf.Clamp((Rig.Distance - 80) / 900f, 0, 1);
        _audio.UpdateAmbience(delta, _dayNight.Night, Mathf.Clamp(busy / 90f, 0, 1), built, height, nearWater, Host.Speed == GameSpeed.Paused);
        _audio.UpdateSirens(delta, _sirens, Host.Speed == GameSpeed.Paused);
    }

    /// <summary>Finds the sirens within earshot: from near by only, and louder towards the middle of the view. Call under the sim lock.</summary>
    private void Listen(SimWorld w)
    {
        _sirens.Clear();
        var close = 1 - Mathf.SmoothStep(160, 480, Rig.Distance);
        if (close <= 0) return;
        var reach = 70 + Rig.Distance * 0.8f;
        foreach (var v in _views)
        {
            if (v.Kind is not (SimWorld.KindPolice or SimWorld.KindAmbulance or SimWorld.KindFireEngine)) continue;
            var at = new Vector3(v.X, v.Y, v.Z);
            var far = new Vector2(v.X - Rig.Target.X, v.Z - Rig.Target.Z).Length() / reach;
            if (far < 1 && w.Hurries(v)) _sirens.Add(new(v.Kind, v.Tag, at, close * (1 - Mathf.SmoothStep(0.1f, 1, far))));
        }
    }

    /// <summary>Jump the calendar to the wanted hour (visual checks only).</summary>
    private void JumpToHour(double hour) => Host.ReadLocked(w =>
    {
        var target = (long)Math.Round(((hour * 3600 - SimClock.StartCalendarSeconds) % 86400 + 86400) % 86400 / SimClock.CalendarPerTick);
        var dayTicks = 72000L;
        var cur = w.Clock.Tick;
        var baseTick = cur - cur % dayTicks;
        var t = baseTick + target;
        while (t < cur) t += dayTicks;
        while (w.Clock.Tick < t - 9000) w.Clock.Tick += 50 * 60;
        while (w.Clock.Tick < t) w.Step();
    });

    /// <summary>Feedback review (--ux=DIR): placement previews, problem bubbles at three zooms, status cards.</summary>
    private async Task UxTour(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        var town = DemoCity.Create(3);
        town.Prebuild(600);
        Host.Replace(town);
        SetSpeed(GameSpeed.Paused);
        // something to complain about: a day of commuting, then the west loses its power and one block its water
        Host.ReadLocked(w =>
        {
            for (var i = 0; i < 72000 + 30000; i++) w.Step();
            foreach (var b in w.Buildings.ToArray())
                if (b is { Kind: BuildingKind.PowerPlant or BuildingKind.SewagePlant, Cell.X: < 56 }) w.Bulldoze(b.Cell, b.Cell);
            for (var i = 0; i < 3000; i++) w.Step();
        });
        async Task Shot(string name, Vector3 target, float dist, float pitch, float yaw, Int2? mouse = null, bool click = false)
        {
            Rig.Target = target;
            Rig.Distance = dist;
            Rig.Pitch = Mathf.DegToRad(pitch);
            Rig.Yaw = Mathf.DegToRad(yaw);
            await Wait(1.2);
            if (mouse is { } m) await Mouse(m, click ? true : null);
            if (click) await Mouse(mouse!.Value, false);
            await Wait(1.0);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"ux {name}");
        }
        static Vector3 At(float x, float y) => new(x * 24, 0, y * 24);

        // paying for the metro: in cash, by bond only, not at all; then the bond in the budget and a line that loses money
        async Task MetroMoney(Int2 first, Int2 last)
        {
            var before = Settings.Language;
            SetSpeed(GameSpeed.Paused);
            async Task Both(string name)
            {
                foreach (var (tag, language) in new[] { ("zh", 0), ("en", 1) })
                {
                    Settings.SetLanguage(language);
                    await Wait(0.8);
                    GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"{name}-{tag}.png"));
                }
                GD.Print($"ux {name}");
            }
            void Books(Action<Budget> change) => Host.ReadLocked(w => change(w.Budget));
            Books(b => (b.Money, b.LastIncome) = (500_000, 60_000));
            Tools.SetTool(Tool.Inspect);
            Tools.SetTool(Tool.MetroLine);
            foreach (var s in new[] { first, last })
            {
                await Mouse(s, true);
                await Mouse(s, false);
            }
            Input.ParseInputEvent(new InputEventKey { Pressed = true, Keycode = Key.Enter });
            await Both("9-pay-cash");
            _hud.AnswerPay(false);
            Books(b => b.Money = 1_000);
            Input.ParseInputEvent(new InputEventKey { Pressed = true, Keycode = Key.Enter });
            await Both("9-pay-bond");
            Books(b => b.LastIncome = 0);
            await Both("9-pay-neither");
            Books(b => b.LastIncome = 60_000);
            await Wait(0.3);
            var lines = 0;
            Host.ReadLocked(w => lines = w.Metro.Lines.Count);
            _hud.AnswerPay(true);
            await Wait(0.5);
            var (id, added) = (-1, 0);
            Host.ReadLocked(w => (id, added) = (w.Metro.Lines[^1].Id, w.Metro.Lines.Count - lines));
            Tools.SetTool(Tool.Inspect);
            ClearSelection();
            _selectedMetro = id;
            await Wait(0.5);
            _hud.AskTrains(5);
            await Both("9-pay-trains");
            _hud.AnswerPay(false);
            Host.ReadLocked(w =>
            {
                for (var i = 0; i < 72000; i++) w.Step();
                (w.Budget.Money, w.Budget.NegativeDays) = (-12_000, 0);
            });
            await Wait(0.3);
            Books(b => b.NegativeDays = 2);
            Domains.Set(Domain.Money);
            await Both("9-line-loss-and-budget");
            Domains.Set(Domain.None);
            Host.ReadLocked(w => GD.Print($"uxcheck metro-money added={added} bonds={w.Budget.Bonds.Count} bondDaily={w.Budget.BondDaily} cost={w.Metro.Line(id)?.CostYesterday} income={w.Metro.Line(id)?.IncomeYesterday}"));
            Books(b => (b.Money, b.NegativeDays) = (500_000, 0));
            ClearSelection();
            Settings.SetLanguage(before);
            SetSpeed(GameSpeed.Normal);
        }

        JumpToHour(10);
        Tools.SetTool(Tool.Power);
        // the build trays in both languages, and a tooltip
        var tongue = Settings.Language;
        async Task Menu(string name, Tool tool, int language)
        {
            Settings.SetLanguage(language);
            Tools.SetTool(Tool.Inspect);
            await Wait(0.2);
            _hud.PressTool(tool);
            await Wait(0.8);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
        await Menu("2-menu-industry-zh", Tool.IndL, 0);
        await Menu("2-menu-industry-en", Tool.IndH, 1);
        await Menu("2-menu-education-zh", Tool.School1, 0);
        await Menu("2-menu-education-en", Tool.School1, 1);
        await Menu("2-menu-safety-zh", Tool.Police, 0);
        await Menu("2-menu-parks-zh", Tool.ParkS, 0);
        await Menu("2-menu-power-zh", Tool.Power, 0);
        await Menu("2-menu-bus-zh", Tool.BusStop, 0);
        async Task Hover(string name, Tool tool, int language)
        {
            Settings.SetLanguage(language);
            Tools.SetTool(Tool.Inspect);
            var at = _hud.ToolPoint(tool);
            for (var i = 0; i < 3; i++)
            {
                Input.ParseInputEvent(new InputEventMouseMotion { Position = at + new Vector2(i, 0), GlobalPosition = at + new Vector2(i, 0), Relative = Vector2.Right });
                await Wait(0.1);
            }
            await Wait(1.2);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
        }
        await Hover("3-tip-oneway-zh", Tool.OneWay, 0);
        await Hover("3-tip-busline-en", Tool.BusLine, 1);
        Settings.SetLanguage(tongue);
        Tools.SetTool(Tool.Inspect);
        await Wait(0.3);

        Tools.SetTool(Tool.Power);
        await Shot("1-ghost-plant", At(34, 106), 210, 40, -30, new Int2(33, 105));
        await Shot("1-ghost-plant-blocked", At(14, 81), 210, 40, -30, new Int2(13, 79));
        _hud.PressTool(Tool.School1);
        await Shot("1-ghost-school", At(54, 74), 620, 50, 0, new Int2(53, 72));
        _hud.PressTool(Tool.ParkL);
        Tools.SetTool(Tool.ParkL);
        await Shot("1-ghost-park", At(54, 74), 330, 45, 20, new Int2(53, 72));
        Tools.SetTool(Tool.University);
        await Shot("1-ghost-university", At(34, 106), 330, 42, -20, new Int2(32, 105));

        Tools.SetTool(Tool.Inspect);
        await Shot("4-bubbles-far", At(44, 80), 1150, 48, -20);
        await Shot("4-bubbles-mid", At(32, 70), 520, 44, -20);
        await Shot("4-bubbles-near", At(29, 66), 230, 40, -20);

        await Shot("5-card-home", At(30, 67), 200, 40, -20, new Int2(30, 67), true);
        Int2 shop = default, factory = default, school = default, plant = default, park = default;
        Host.ReadLocked(w =>
        {
            foreach (var b in w.Buildings)
            {
                if (b is null) continue;
                if (b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Commercial, Level: >= 2 } && shop == default) shop = b.Cell;
                if (b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Industrial } && factory == default && b.Cell.X > 60) factory = b.Cell;
                if (b.Kind == BuildingKind.HighSchool) school = b.Cell;
                if (b.Kind == BuildingKind.PowerPlant && b.Cell.X > 55) plant = b.Cell;
                if (b.Kind == BuildingKind.LargePark) park = b.Cell;
            }
        });
        await Shot("5-card-shop", At(shop.X, shop.Y), 230, 42, 15, shop, true);
        await Shot("5-card-factory", At(factory.X, factory.Y), 230, 42, 15, factory, true);
        Settings.SetLanguage(1);
        await Shot("5-card-factory-en", At(factory.X, factory.Y), 230, 42, 15, factory, true);
        Settings.SetLanguage(tongue);
        await Shot("5-card-school", At(school.X + 1, school.Y + 1), 260, 42, 15, school, true);
        await Shot("5-card-plant", At(plant.X + 1, plant.Y + 1), 260, 42, 200, plant, true);
        await Shot("5-card-park", At(park.X + 1, park.Y + 1), 260, 42, 15, park, true);
        JumpToHour(21.5);
        await Shot("5-card-night", At(shop.X, shop.Y), 230, 42, 15, shop, true);
        ClearSelection();
        Tools.SetTool(Tool.Bulldoze);
        await Shot("5-bulldoze-night", At(shop.X, shop.Y), 230, 42, 15, shop);
        // the questions: tearing down a plant, and heavy graphics with their five-second second thought
        await Shot("8-ask-bulldoze", At(plant.X + 1, plant.Y + 1), 260, 42, 200, plant, true);
        _hud.Answer(false);
        Tools.SetTool(Tool.Inspect);
        var quality = Settings.Quality;
        Settings.SetQuality(1);
        _hud.ShowSettings();
        _hud.PickQuality(2);
        await Shot("8-ask-quality", At(shop.X, shop.Y), 230, 42, 15);
        _hud.Answer(true);
        await Wait(1.5);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "8-ask-keep.png"));
        await Wait(5);
        var plantStill = false;
        Host.ReadLocked(w => plantStill = w.BuildingOn(plant) is not null);
        GD.Print($"uxcheck quality-after-timeout={Settings.Quality} plantStill={plantStill}");
        Settings.SetQuality(quality);
        _hud.HideSettings();

        // the domain maps: every view of every domain over the west half, at night on purpose (a map must still read as day)
        ClearSelection();
        SetSpeed(GameSpeed.Normal);
        foreach (var (d, views) in OpenCity.Game.Domains.Views)
            // the map of one building needs one to be selected
            for (var v = 0; v < views.Length && d != Domain.Building; v++)
            {
                Tools.SetTool(Tool.Inspect);
                Domains.Set(d, v);
                await Shot($"6-map-{views[v].Key.Replace('.', '-')}", At(40, 74), 900, 52, 0);
            }
        // the industry map in English, then a park nobody can move into and one that stands idle
        Settings.SetLanguage(1);
        Domains.Set(Domain.Industry);
        await Shot("6-map-industry-kind-en", At(40, 74), 900, 52, 0);
        Settings.SetLanguage(0);
        var plot = new Int2(66, 60);
        Host.ReadLocked(w =>
        {
            w.Budget.Money += 1_000_000;
            w.PaintIndustry(plot, new(plot.X + 4, plot.Y + 4), IndustryKind.Headquarters);
            w.PaintIndustry(new(plot.X + 7, plot.Y), new(plot.X + 11, plot.Y + 4), IndustryKind.Manufacturing);
        });
        Domains.Set(Domain.Industry, "industry.open");
        await Shot("6-map-industry-blocked", At(plot.X + 5, plot.Y + 2), 330, 48, 0, new Int2(plot.X + 2, plot.Y + 2));
        JumpToHour(0.5);
        // and one of each other reason to go
        Host.ReadLocked(w =>
        {
            var n = 0;
            foreach (var b in w.Buildings)
                if (b is { Industry: IndustryKind.Logistics, Abandoned: false }) (b.Exit, b.BadDays) = ((ExitReason)(1 + n++ % 4), 1);
        });
        _bubbles.Invalidate();
        Domains.Set(Domain.Industry, "industry.commute");
        await Shot("6-map-industry-leaving", At(32, 66), 270, 48, 0);
        Settings.SetLanguage(tongue);
        Domains.Set(Domain.Police, "police.live");
        await Shot("6-map-police-live-close", At(38, 73), 330, 45, 20);
        // a few emergencies to look at: fires and calls around the west half
        Int2 fireAt = default, callAt = default;
        Host.ReadLocked(w =>
        {
            var n = 0;
            foreach (var b in w.Buildings)
            {
                if (b is not { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 } || b.Cell.X > 70) continue;
                if (++n % 23 == 0 && w.StartFire(b.Cell)) fireAt = b.Cell;
                if (n % 11 == 0 && b.Zone == ZoneType.Residential && w.StartCall(b.Cell)) callAt = b.Cell;
            }
        });
        await Wait(4);
        Domains.Set(Domain.Fire);
        await Shot("6-map-fire-live-close", At(fireAt.X, fireAt.Y), 420, 45, 20);
        Domains.Set(Domain.Health);
        await Shot("6-map-health-live-close", At(callAt.X, callAt.Y), 420, 45, 20);
        // the metro up close: trains on the line, columns of waiting people, then the line panel
        var stations = new List<Int2>();
        Host.ReadLocked(w =>
        {
            foreach (var b in w.Buildings)
                if (b is { Kind: BuildingKind.MetroStation }) stations.Add(b.Cell);
        });
        if (stations.Count >= 2)
        {
            var mid = stations[stations.Count / 2];
            JumpToHour(8);
            await Wait(4);
            // a bus stop by the station: a place to change
            Host.ReadLocked(w =>
            {
                for (var dy = -2; dy <= 2; dy++)
                for (var dx = -2; dx <= 2; dx++)
                {
                    var at = mid + new Int2(dx, dy);
                    if (Math.Abs(dx) + Math.Abs(dy) <= 2 && !w.Buses.Stops.Keys.Any(k => w.IsInterchange(Grid.FromIndex(k))) && w.Roads.IsRoad(at)) w.ToggleBusStop(at);
                }
                GD.Print($"uxcheck interchanges={w.Buses.Stops.Keys.Count(k => w.IsInterchange(Grid.FromIndex(k)))}");
            });
            Domains.Set(Domain.Metro);
            await Shot("6-map-metro-transfer-close", At(mid.X, mid.Y), 420, 42, 20);
            Domains.Set(Domain.Metro, "metro.waiting");
            await Shot("6-map-metro-waiting-close", At(mid.X, mid.Y), 520, 42, 20);
            Domains.Set(Domain.Parks, "parks.visitors");
            await Shot("6-map-parks-visitors-close", At(40, 74), 520, 38, 20);
            Domains.Set(Domain.Bus, "bus.waiting");
            await Shot("6-map-bus-waiting-close", At(40, 74), 420, 38, 20);
            Domains.Set(Domain.None);
            await Shot("9-metro-line-panel", At(mid.X, mid.Y), 520, 45, 20, mid, true);
            Tools.SetTool(Tool.MetroLine);
            await Mouse(stations[0], true);
            await Mouse(stations[0], false);
            await Shot("9-metro-line-drawing", At(mid.X, mid.Y), 620, 48, 20, stations[1]);
            await MetroMoney(stations[0], stations[^1]);
            Tools.SetTool(Tool.Inspect);
            Host.ReadLocked(w => GD.Print($"uxcheck metro lines={w.Metro.Lines.Count} trains={w.TrainsOut} riders={w.Metro.RidersToday} waiting={w.Metro.WaitingTotal}"));
        }
        Domains.Set(Domain.None);
        // the regrouped toolbar: each tray, with its domain map behind it
        Settings.SetLanguage(0);
        foreach (var (name, tool, low) in new[] { ("roads", Tool.Road4, false), ("zoneR", Tool.ZoneR, false), ("police", Tool.Police, false), ("fire", Tool.Fire, false), ("parks", Tool.Amusement, false), ("metro", Tool.MetroLine, false), ("bus", Tool.BusLine, false), ("water", Tool.Water, false) })
        {
            Tools.SetTool(Tool.Inspect);
            await Wait(0.2);
            _hud.PressTool(tool, low);
            await Shot("7-tray-" + name, At(40, 74), 700, 50, 0);
        }
        Settings.SetLanguage(1);
        Tools.SetTool(Tool.Inspect);
        _hud.PressTool(Tool.Police);
        Domains.Set(Domain.Police, "police.live");
        await Shot("7-tray-police-en", At(40, 74), 700, 50, 0);
        Settings.SetLanguage(tongue);
        Tools.SetTool(Tool.Inspect);
        Domains.Set(Domain.None);
        // prepared land nobody has taken for a week
        var bare = SimWorld.CreateNew(3);
        bare.PlaceRoad(new(SimWorld.StreetEndX, 80), new(28, 80), 2);
        bare.PlaceRoad(new(28, 75), new(48, 75), 2);
        bare.PaintIndustry(new(40, 70), new(44, 74), IndustryKind.Manufacturing);
        for (var i = 0; i < 72000 * 6 + 1000; i++) bare.Step();
        Host.Replace(bare);
        await Shot("4-bubble-idle-land", At(42, 73), 260, 45, 0);
        GetTree().Quit();
    }

    /// <summary>
    /// Model review (--models=DIR): every hand-placed building alone on a street, by day and by night,
    /// then close views of grown streets in the sample town.
    /// </summary>
    private async Task Gallery(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        async Task Shot(string name, Vector3 target, float dist, float pitch, float yaw)
        {
            Rig.Target = target;
            Rig.Distance = dist;
            Rig.Pitch = Mathf.DegToRad(pitch);
            Rig.Yaw = Mathf.DegToRad(yaw);
            await Wait(2.0);
            // a covered window does not draw by itself
            RenderingServer.ForceDraw();
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name + ".png"));
            GD.Print($"model {name}");
        }

        var kinds = new[]
        {
            BuildingKind.PowerPlant, BuildingKind.WaterPump, BuildingKind.SewagePlant, BuildingKind.GarbageDump, BuildingKind.MetroStation,
            BuildingKind.ElementarySchool, BuildingKind.HighSchool, BuildingKind.University, BuildingKind.SmallPark, BuildingKind.LargePark,
            BuildingKind.PoliceStation, BuildingKind.FireStation, BuildingKind.Clinic, BuildingKind.MetroPortal,
        };
        var empty = SimWorld.CreateEmpty(1);
        empty.Budget.Money = 10_000_000;
        empty.PlaceRoad(new Int2(26, 80), new Int2(26 + kinds.Length * 6, 80), 2);
        for (var i = 0; i < kinds.Length; i++)
        {
            var at = new Int2(30 + i * 6, 81);
            if (kinds[i] == BuildingKind.MetroStation) empty.PlaceStation(at);
            else empty.PlaceUtility(at, kinds[i]);
        }
        Host.Replace(empty);
        SetSpeed(GameSpeed.Normal);
        await Wait(1.0);
        foreach (var hour in new[] { 10.0, 21.5 })
        {
            JumpToHour(hour);
            for (var i = 0; i < kinds.Length; i++)
            {
                var size = Specs.Size(kinds[i]);
                var mid = new Vector3((30 + i * 6 + size / 2f) * 24, 0, (81 + size / 2f) * 24);
                var tag = hour < 12 ? "day" : "night";
                await Shot($"{tag}-{i:00}-{kinds[i]}", mid, 55 + size * 42, 34, 205);
                if (hour < 12) await Shot($"{tag}-{i:00}-{kinds[i]}-back", mid, 55 + size * 42, 40, 40);
            }
        }

        // the four industries side by side: a row per level, four of each
        Host.Replace(SimWorld.CreateEmpty(1));
        var row = Add(new Node3D());
        foreach (var kind in IndustrySpecs.All)
        for (var l = 0; l < 3; l++)
        for (var n = 0; n < 4; n++)
        {
            var model = Portrait(kind, (byte)(l + 1), 11 + n * 37 + l * 5);
            row.AddChild(model);
            model.Position = new Vector3((31.5f + ((int)kind - 1) * 5 + n) * 24, 0, (71.5f + l * 6) * 24);
        }
        await Wait(1.0);
        foreach (var hour in new[] { 10.0, 21.5 })
        {
            JumpToHour(hour);
            var tag = hour < 12 ? "day" : "night";
            for (var l = 0; l < 3; l++) await Shot($"industry-{tag}-level{l + 1}", new Vector3(41 * 24, 0, (71 + l * 6) * 24), 330, 30, 0);
            await Shot($"fab-{tag}", new Vector3(43 * 24, 14, 83.5f * 24), 130, 26, 25);
            await Shot($"fab-{tag}-back", new Vector3(43 * 24, 14, 83.5f * 24), 130, 30, 200);
            await Shot($"hq-{tag}", new Vector3(48.5f * 24, 60, 83.5f * 24), 230, 22, 20);
            await Shot($"hq-{tag}-plaza", new Vector3(47 * 24, 10, 83.5f * 24), 75, 18, 15);
            await Shot($"hq-{tag}-roof", new Vector3(47 * 24, 90, 83.5f * 24), 90, 38, 200);
            await Shot($"industry-{tag}-city", new Vector3(41 * 24, 0, 77 * 24), 800, 45, 20);
        }
        row.QueueFree();

        var town = DemoCity.Create(3);
        town.Prebuild(600);
        Host.Replace(town);
        await Wait(1.0);
        var spots = new[] { new Int2(34, 75), new Int2(44, 80), new Int2(51, 72), new Int2(56, 86), new Int2(40, 90), new Int2(27, 70), new Int2(48, 64), new Int2(62, 78) };
        foreach (var hour in new[] { 10.0, 21.5 })
        {
            JumpToHour(hour);
            var tag = hour < 12 ? "day" : "night";
            for (var i = 0; i < spots.Length; i++)
                await Shot($"town-{tag}-{i}", new Vector3(spots[i].X * 24, 0, spots[i].Y * 24), i % 2 == 0 ? 150 : 260, 34, -25 + i * 40);
            await Shot($"town-{tag}-wide", new Vector3(44 * 24, 0, 80 * 24), 800, 40, 15);
        }
        GetTree().Quit();
    }

    // ---------- screenshot autopilot (for development checks) ----------
    private async Task Autopilot(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(true);
        await Wait(1.0);
        var shots = new (string name, double hour, Vector3 target, float dist, float pitch, float yaw, bool overlay)[]
        {
            ("01-morning-wide", 8.2, new Vector3(44 * 24, 0, 80 * 24), 1300, 50, -35, false),
            ("02-street", 8.4, new Vector3(34 * 24, 0, 75 * 24), 220, 32, -20, false),
            ("03-dusk", 18.6, new Vector3(44 * 24, 0, 80 * 24), 900, 38, 40, false),
            ("04-night", 21.5, new Vector3(44 * 24, 0, 80 * 24), 700, 42, 10, false),
            ("05-traffic", 8.6, new Vector3(41 * 24, 0, 80 * 24), 800, 70, 0, true),
        };
        foreach (var s in shots)
        {
            JumpToHour(s.hour);
            Rig.Target = s.target;
            Rig.Distance = s.dist;
            Rig.Pitch = Mathf.DegToRad(s.pitch);
            Rig.Yaw = Mathf.DegToRad(s.yaw);
            SetOverlay(s.overlay);
            await Wait(2.5);
            var img = GetViewport().GetTexture().GetImage();
            img.SavePng(Path.Combine(dir, s.name + ".png"));
            GD.Print($"shot {s.name} fps={Engine.GetFramesPerSecond()}");
        }
        // bus lines: routes on, at the stop the two demo lines share
        Tools.SetTool(Tool.BusLine);
        SetOverlay(false);
        Rig.Target = new Vector3(46 * 24, 0, 80 * 24);
        Rig.Distance = 300;
        Rig.Pitch = Mathf.DegToRad(48);
        Rig.Yaw = Mathf.DegToRad(-15);
        await Wait(2.5);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "06-bus-routes.png"));
        Tools.SetTool(Tool.Inspect);
        Rig.Target = new Vector3(36 * 24, 0, 80 * 24);
        Rig.Distance = 95;
        Rig.Pitch = Mathf.DegToRad(50);
        Rig.Yaw = 0;
        await Wait(2.5);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "07-bus-stop.png"));
        // the river, the bridge and the waterfront district
        var bridgeX = 86;
        Host.ReadLocked(w =>
        {
            for (var x = 70; x < Grid.Size; x++)
                if (w.Water[Grid.Index(x, 80)]) { bridgeX = x + 2; break; }
        });
        Rig.Target = new Vector3(bridgeX * 24, 0, 80 * 24);
        Rig.Distance = 420;
        Rig.Pitch = Mathf.DegToRad(42);
        Rig.Yaw = Mathf.DegToRad(-30);
        await Wait(4);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "08-river.png"));
        Rig.Distance = 110;
        Rig.Pitch = Mathf.DegToRad(30);
        await Wait(2.5);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "09-bridge.png"));
        // the highway where the street into town meets it
        Rig.Target = new Vector3(SimWorld.HighwayX * 24 + 60, 0, 80 * 24);
        Rig.Distance = 230;
        Rig.Pitch = Mathf.DegToRad(40);
        Rig.Yaw = Mathf.DegToRad(35);
        await Wait(2.5);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "10-highway.png"));
        GetTree().Quit();
    }

    // ---------- input-driven playtest: builds a small town through the real mouse path ----------
    /// <summary>Demo city at 1×, street-level view: print frame rate and frame-time split, then quit.</summary>
    private async Task FpsProbe()
    {
        _probing = true;
        _hud.HideStart();
        NewCity(true);
        Rig.Distance = 420;
        Rig.Pitch = Mathf.DegToRad(42);
        await Wait(6);
        for (var i = 0; i < 4; i++)
        {
            await Wait(2);
            GD.Print($"FPS {Engine.GetFramesPerSecond()} process={Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.0}ms draws={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} prims={Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)} {_frameSplit}");
        }
        GetTree().Quit();
    }

    /// <summary>Saves what is on screen; without a screen (--headless) there is nothing to save.</summary>
    private void Picture(string path)
    {
        if (DisplayServer.GetName() != "headless") GetViewport().GetTexture().GetImage().SavePng(path);
    }

    private async Task Playtest(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        NewCity(false);
        // the town of this test stands a little way in from the end of the first street
        Host.ReadLocked(w => w.PlaceRoad(new(SimWorld.StreetEndX, 80), new(28, 80), 4));
        Rig.Target = new Vector3(37 * 24, 0, 81 * 24);
        Rig.Distance = 700;
        Rig.Pitch = Mathf.DegToRad(80);
        Rig.Yaw = 0;
        // first frames compile shaders; injected clicks during that stall can be lost
        await Wait(4);

        async Task Drag(Tool tool, Int2 a, Int2 b)
        {
            Tools.SetTool(tool);
            await Mouse(a, false);
            await Mouse(a, true);
            await Mouse(b, null);
            await Mouse(b, false);
        }

        await Drag(Tool.Road4, new Int2(28, 80), new Int2(45, 80));
        await Drag(Tool.Road2, new Int2(35, 74), new Int2(35, 86));
        await Drag(Tool.ZoneR, new Int2(29, 78), new Int2(34, 79));
        await Drag(Tool.ZoneR, new Int2(36, 78), new Int2(40, 79));
        await Drag(Tool.ZoneC, new Int2(41, 78), new Int2(44, 79));
        await Drag(Tool.IndM, new Int2(36, 81), new Int2(44, 82));
        await Drag(Tool.Power, new Int2(29, 81), new Int2(29, 81));
        await Drag(Tool.Water, new Int2(31, 81), new Int2(31, 81));
        await Drag(Tool.OneWay, new Int2(35, 76), new Int2(35, 76));
        await Drag(Tool.Sewage, new Int2(33, 81), new Int2(33, 81));
        await Drag(Tool.Dump, new Int2(36, 83), new Int2(36, 83));
        // the metro costs more than a new town has; each piece is confirmed, the stations in cash
        Host.ReadLocked(w => w.Budget.Money += 200_000);
        async Task Confirm()
        {
            await Wait(0.3);
            GD.Print($"PLAYTEST asked={Asking}");
            _hud.AnswerPay(true);
            await Wait(0.3);
        }
        await Drag(Tool.Station, new Int2(34, 77), new Int2(34, 77));
        await Confirm();
        await Drag(Tool.Station, new Int2(45, 81), new Int2(45, 81));
        await Confirm();
        // a metro line is clicked together station by station and closed with Enter
        Tools.SetTool(Tool.MetroLine);
        foreach (var station in new[] { new Int2(34, 77), new Int2(45, 81) })
        {
            await Mouse(station, true);
            await Mouse(station, false);
        }
        Input.ParseInputEvent(new InputEventKey { Pressed = true, Keycode = Key.Enter });
        long before = 0, metroCost = 0;
        Host.ReadLocked(w => before = w.Budget.Money);
        await Confirm();
        Host.ReadLocked(w => metroCost = before - w.Budget.Money);
        // a line to the outside: from a station to the edge of the map, where it ends by itself
        Host.ReadLocked(w => w.Budget.Money += 400_000);
        Tools.SetTool(Tool.MetroLine);
        Input.ParseInputEvent(new InputEventKey { Pressed = false, Keycode = Key.Enter });
        var brink = new Int2(0, 78);
        var (townAt, townFar) = (Rig.Target, Rig.Distance);
        // the edge of the map has to show beside the panel on the left
        (Rig.Target, Rig.Distance) = (new Vector3(10 * 24, 0, 81 * 24), 1200);
        await Wait(0.5);
        await Mouse(brink, true);
        await Mouse(brink, false);
        await Mouse(new Int2(0, 70), true); // two ends outside and nothing between: ignored
        await Mouse(new Int2(0, 70), false);
        var waiting = Tools.PendingMetro.Count;
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true });
        await Wait(0.2);
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false });
        await Wait(0.2);
        Tools.SetTool(Tool.MetroLine);
        // the first way out is turned down when the bill comes; the next one takes its place
        foreach (var stop in new[] { new Int2(34, 77), new Int2(0, 70), brink })
        {
            await Mouse(stop, true);
            await Mouse(stop, false);
            if (stop.Y == 70) _hud.AnswerPay(false);
        }
        await Confirm();
        Host.ReadLocked(w => GD.Print($"PLAYTEST-PORTAL firstTwo={waiting} lines={w.Metro.Lines.Count} outside={w.OutsideLines} portal={w.BuildingOn(brink)?.Kind} left={Tools.PendingMetro.Count}"));
        (Rig.Target, Rig.Distance) = (townAt, townFar);
        await Wait(0.5);
        // a school from the toolbar's group button, and a park
        _hud.PressTool(Tool.School1);
        await Drag(Tool.School1, new Int2(36, 76), new Int2(36, 76));
        await Drag(Tool.ParkS, new Int2(41, 78), new Int2(41, 78));

        async Task Click(Int2 c)
        {
            await Mouse(c, false);
            await Mouse(c, true);
            await Mouse(c, false);
        }
        Int2[] busStops = [new(31, 80), new(42, 80), new(35, 84)];
        Tools.SetTool(Tool.BusStop);
        foreach (var s in busStops) await Click(s);
        Tools.SetTool(Tool.BusLine);
        foreach (var s in busStops) await Click(s);
        await Wait(0.3);
        Picture(Path.Combine(dir, "p0-drawing-line.png"));
        await Click(busStops[0]); // back on the first stop: closes the loop
        await Drag(Tool.BusLane, new Int2(29, 80), new Int2(44, 80));
        // one diagonal drag: two runs joined by bends, with homes along it
        Rig.Target += new Vector3(0, 0, 4 * 24); // its end has to show above the toolbar
        await Wait(0.5);
        await Drag(Tool.Road2, new Int2(35, 87), new Int2(41, 90));
        await Drag(Tool.ZoneR, new Int2(36, 88), new Int2(40, 89));
        Rig.Target = townAt;
        Tools.SetTool(Tool.Inspect);
        SetSpeed(GameSpeed.Fastest);
        await Wait(1);
        Picture(Path.Combine(dir, "p1-built.png"));
        await Wait(25);
        Host.ReadLocked(w => GD.Print($"PLAYTEST roads={w.Roads.RoadCellCount} buildings={w.Buildings.Count(b => b is not null)} pop={w.Population} jobs={w.Jobs} money={w.Budget.Money} industryCells={w.Industry.Count(k => k != IndustryKind.None)} oneway={w.Roads.OneWay[Grid.Index(35, 76)]} cars={w.Traffic.Count} metroLines={w.Metro.Lines.Count} metroCost={metroCost} bondDaily={w.Budget.BondDaily} busStops={w.Buses.Stops.Count} busLines={w.Buses.Lines.Count} loop={w.Buses.Lines.FirstOrDefault()?.Loop} buses={w.BusesOut} busLane={w.Roads.BusLane.Count(b => b)} busRiders={w.Buses.RidersToday + w.Buses.RidersYesterday}"));
        Rig.Distance = 420;
        Rig.Pitch = Mathf.DegToRad(45);
        Rig.Yaw = Mathf.DegToRad(-30);
        await Wait(2);
        Picture(Path.Combine(dir, "p2-grown.png"));
        Rig.Target = new Vector3(34 * 24, 0, 80 * 24);
        Rig.Distance = 160;
        Rig.Pitch = Mathf.DegToRad(32);
        await Wait(2);
        Picture(Path.Combine(dir, "p3-street.png"));
        Rig.Target = new Vector3(37 * 24, 0, 81 * 24);
        Rig.Distance = 560;
        Rig.Pitch = Mathf.DegToRad(70);
        Domains.Set(Domain.Water);
        await Wait(1.5);
        Picture(Path.Combine(dir, "p4-underground.png"));
        Domains.Set(Domain.None);
        _hud.ShowSettings();
        await Wait(1);
        Picture(Path.Combine(dir, "p5-settings.png"));
        _hud.HideSettings();
        // click a stop: the line panel opens and the route shows
        SetSpeed(GameSpeed.Normal);
        Rig.Target = new Vector3(36 * 24, 0, 81 * 24);
        Rig.Distance = 330;
        Rig.Pitch = Mathf.DegToRad(55);
        Rig.Yaw = 0;
        await Wait(0.5);
        await Click(new Int2(42, 80));
        await Wait(2);
        Picture(Path.Combine(dir, "p6-bus-line.png"));

        // slider: more buses on the selected line; then another line, finished with a right-click (back and forth)
        await Button(_hud.LineSliderPoint(0.5f), MouseButton.Left);
        // the stops have to show above the tray
        (Rig.Target, Rig.Distance, Rig.Pitch) = (new Vector3(36 * 24, 0, 86 * 24), 560, Mathf.DegToRad(70));
        await Wait(0.5);
        Tools.SetTool(Tool.BusLine);
        await Click(busStops[1]);
        await Click(busStops[2]);
        await Button(Rig.Camera.UnprojectPosition(new Vector3(38 * 24, 0, 83 * 24)), MouseButton.Right);
        await Wait(0.5);
        Host.ReadLocked(w => GD.Print($"PLAYTEST-BUS lines={w.Buses.Lines.Count} buses0={w.Buses.Lines[0].Buses} loops={string.Join(",", w.Buses.Lines.Select(l => l.Loop))} tool={Tools.Tool}"));
        // dragging from a painted cell takes the bus lane off again; the panel's bin deletes the selected line
        await Drag(Tool.BusLane, new Int2(29, 80), new Int2(32, 80));
        Tools.SetTool(Tool.Inspect);
        await Click(busStops[1]);
        await Wait(0.5);
        var picked = _selectedLine;
        await Button(_hud.LineDeletePoint(), MouseButton.Left);
        await Wait(0.5);
        Host.ReadLocked(w => GD.Print($"PLAYTEST-BUS2 busLane={w.Roads.BusLane.Count(b => b)} picked={picked} lines={w.Buses.Lines.Count} selected={_selectedLine}"));
        Tools.SetTool(Tool.Inspect);
        Rig.Target = new Vector3(42 * 24, 0, 80 * 24);
        Rig.Distance = 70;
        Rig.Pitch = Mathf.DegToRad(28);
        Rig.Yaw = Mathf.DegToRad(-25);
        await Wait(4);
        Picture(Path.Combine(dir, "p7-bus-stop.png"));
        Rig.Target = new Vector3(38.5f * 24, 0, 88.5f * 24);
        Rig.Distance = 150;
        Rig.Pitch = Mathf.DegToRad(52);
        Rig.Yaw = Mathf.DegToRad(20);
        await Wait(3);
        Picture(Path.Combine(dir, "p8-bend.png"));
        Host.ReadLocked(w => GD.Print($"PLAYTEST-MAP bends={(w.Roads.IsBend(Grid.Index(35, 87), out _, out _) ? 1 : 0) + (w.Roads.IsBend(Grid.Index(41, 87), out _, out _) ? 1 : 0)} low={w.LowDensity.Count(b => b)} water={w.Water.Count(b => b)} highway={w.Roads.Highway.Count(b => b)} through={w.ThroughToday} schools={w.Buildings.Count(b => b is { Kind: BuildingKind.ElementarySchool })} parks={w.Buildings.Count(b => b is { Kind: BuildingKind.SmallPark })} parkLift={w.ParkBonusAt(new Int2(42, 78)):0.00}"));
        // look first, choose later
        Tools.SetTool(Tool.Inspect);
        string State() => $"{(_hud.TrayOpen ? "tray" : "-")}/{Tools.Tool}/{Domains.Current}/{(_hud.CardPicked ? "card" : "-")}";
        await Button(_hud.ToolPoint(Tool.School1), MouseButton.Left);
        await Wait(0.3);
        var browse = State();
        Int2 shown = default;
        Host.ReadLocked(w => shown = w.Buildings.First(b => b is { Kind: BuildingKind.PowerPlant })!.Cell);
        Rig.Target = new Vector3(shown.X * 24, 0, shown.Y * 24);
        await Wait(0.3);
        await Click(shown);
        await Wait(0.3);
        var looked = _selected is not null;
        await Button(_hud.CardPoint(Tool.School2), MouseButton.Left);
        var chosen = State();
        await Button(GetViewport().GetVisibleRect().GetCenter(), MouseButton.Right);
        var putDown = State();
        await Button(GetViewport().GetVisibleRect().GetCenter(), MouseButton.Right);
        var closed = State();
        await Button(_hud.ToolPoint(Tool.Power), MouseButton.Left);
        await Button(_hud.ToolPoint(Tool.Power), MouseButton.Left);
        var twice = State();
        await Button(_hud.ToolPoint(Tool.Power), MouseButton.Left);
        LeaveCity();
        // the mouse button puts the tray away and stays on the map, however often; the cross, Escape and right click leave it
        async Task<string> MapOnly()
        {
            await Button(_hud.ToolPoint(Tool.School1), MouseButton.Left);
            await Wait(0.3);
            await Button(_hud.CardPoint(Tool.School2), MouseButton.Left);
            await Button(_hud.ToolPoint(Tool.Inspect), MouseButton.Left);
            var once = State();
            await Button(_hud.ToolPoint(Tool.Inspect), MouseButton.Left);
            await Wait(0.3);
            return once + " " + State();
        }
        var mapOnly = await MapOnly();
        await Button(_hud.LeaveMapPoint, MouseButton.Left);
        var cross = State();
        await MapOnly();
        await Button(GetViewport().GetVisibleRect().GetCenter(), MouseButton.Right);
        var right = State();
        await MapOnly();
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
        await Wait(0.2);
        var escape = State();
        await MapOnly();
        await Button(_hud.ToolPoint(Tool.Bulldoze), MouseButton.Left);
        var bulldoze = State();
        LeaveCity();
        GD.Print($"PLAYTEST-BROWSE2 mapOnly={mapOnly} cross={cross} right={right} escape={escape} bulldoze={bulldoze}");
        GD.Print($"PLAYTEST-BROWSE open={browse} looked={looked} chosen={chosen} putDown={putDown} closed={closed} twice={twice} left={State()}");

        // the figures at the top left open their maps and close them again; the clock jumps ahead once the settings allow it
        {
            var could = Settings.TimeJump;
            Settings.SetTimeJump(false);
            await Button(_hud.DoorPoint("open.money"), MouseButton.Left);
            var money = State();
            await Button(_hud.DoorPoint("open.people"), MouseButton.Left);
            var people = State();
            await Button(_hud.DoorPoint("open.people"), MouseButton.Left);
            var shut = State();
            await Button(_hud.DoorPoint("open.demand"), MouseButton.Left);
            var wants = $"{_hud.WantsOpen}/{Domains.Current}";
            await Button(_hud.DoorPoint("open.demand"), MouseButton.Left);
            wants += $" {_hud.WantsOpen}";
            await Button(_hud.DoorPoint("open.jump"), MouseButton.Left);
            var locked = !_hud.JumpOpen;
            _hud.ShowSettings();
            await Wait(0.3);
            await Button(_hud.AllowJumpPoint, MouseButton.Left);
            var allowed = Settings.TimeJump;
            _hud.HideSettings();
            await Button(_hud.DoorPoint("open.jump"), MouseButton.Left);
            await Wait(0.3);
            SetSpeed(GameSpeed.Paused);
            await Button(_hud.JumpSliderPoint(0.01f), MouseButton.Left);
            await Wait(0.3);
            Picture(Path.Combine(dir, "play-jump.png"));
            long Now() { long t = 0; Host.ReadLocked(w => t = w.Clock.Tick); return t; }
            var from = Now();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await Button(_hud.JumpGoPoint, MouseButton.Left);
            var ran = _hud.Jumping && !_hud.JumpOpen;
            await Wait(0.05);
            Picture(Path.Combine(dir, "play-jump-run.png"));
            while (_hud.Jumping && clock.Elapsed.TotalSeconds < 120) await Wait(0.1);
            await Wait(0.3);
            GD.Print($"PLAYTEST-DOORS money={money} people={people} shut={shut} wants={wants} locked={locked} allowed={allowed} ran={ran} jumped={Now() - from}=={60 * SimClock.TicksPerGameMinute} in={clock.Elapsed.TotalSeconds:0.0}s closed={!_hud.JumpOpen}");
            Settings.SetTimeJump(could);
            LeaveCity();
        }

        // moving: pick a building up from its card, change one's mind, then put it down for real
        {
            var id = -1;
            Int2 from = default, to = default;
            Host.ReadLocked(w =>
            {
                w.Budget.Money = 1_000_000;
                var b = w.Buildings.Find(x => x is { Kind: BuildingKind.ElementarySchool or BuildingKind.Clinic or BuildingKind.PowerPlant })!;
                (id, from) = (b.Id, b.Cell);
                for (var d = 2; d < 40 && to == default; d++)
                for (var k = -d; k <= d && to == default; k++)
                    if (w.CanMove(id, from + new Int2(k, d))) to = from + new Int2(k, d);
            });
            long Cash() { long m = 0; Host.ReadLocked(w => m = w.Budget.Money); return m; }
            Int2 Where() { Int2 c = default; Host.ReadLocked(w => c = w.Buildings[id]!.Cell); return c; }
            SetSpeed(GameSpeed.Paused);
            // far enough up that the new place is on screen too
            (Rig.Target, Rig.Distance, Rig.Pitch) = (new Vector3(from.X * 24, 0, from.Y * 24), 500, Mathf.DegToRad(80));
            await Wait(0.5);
            await Click(from);
            await Wait(0.3);
            await Button(_hud.MovePoint, MouseButton.Left);
            var carried = Tools.Tool;
            await Mouse(to, false);
            await Wait(0.3);
            var price = Tools.PreviewCost;
            Picture(Path.Combine(dir, "play-move.png"));
            var cash = Cash();
            await Button(GetViewport().GetMousePosition(), MouseButton.Right);
            var cancelled = $"{Tools.Tool}/{Cash() == cash}/{Where() == from}";
            Select(from);
            await Wait(0.3);
            await Button(_hud.MovePoint, MouseButton.Left);
            await Click(to);
            await Wait(0.5);
            GD.Print($"PLAYTEST-MOVE picked={carried} cancelled={cancelled} moved={Where() == to} paid={cash - Cash()}=={price} tool={Tools.Tool} card={_data.Selected?.Id == id}");
            Domains.Set(Domain.Money, 1);
            Select(to);
            await Wait(0.4);
            var cardShown = _data.Selected?.Id == id;
            await Button(_hud.CloseCardPoint, MouseButton.Left);
            await Wait(0.3);
            GD.Print($"PLAYTEST-CARD shown={cardShown} closed={_data.Selected is null} map={Domains.Current}");
            ClearSelection();
            Domains.Set(Domain.None);
        }

        // metro money: what must not happen by accident
        var rail = -1;
        int Trains() { var n = 0; Host.ReadLocked(w => n = w.Metro.Line(rail)?.Trains ?? -1); return n; }
        Host.ReadLocked(w => (rail, w.Budget.Money) = (w.Metro.Lines[0].Id, 1_000_000));
        ClearSelection();
        _selectedMetro = rail;
        await Wait(0.5);
        await Button(_hud.LineSliderPoint(0.6f), MouseButton.Left);
        var asked = Asking;
        await Button(_hud.LineSliderPoint(0.02f), MouseButton.Left);
        var trainsBehindQuestion = Trains();
        _hud.AnswerPay(false);
        await Wait(0.3);
        await Button(_hud.LineSliderPoint(0.5f), MouseButton.WheelDown);
        var trainsAfterWheel = Trains();
        _hud.AnswerPay(false);
        await Button(_hud.LineDeletePoint(), MouseButton.Left);
        await Wait(0.3);
        GD.Print($"PLAYTEST-PAY asked={asked} behind={trainsBehindQuestion} wheel={trainsAfterWheel} kept={Trains() > 0} deleteAsked={Asking}");
        if (Asking) _hud.Answer(false);
        ClearSelection();
        Host.ReadLocked(w => (w.Budget.Money, w.Budget.LastIncome) = (10_000, 100_000));
        // beside the street every new town starts with
        Int2 kerb = default;
        Host.ReadLocked(w => kerb = Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex).First(c => c.X == SimWorld.StreetEndX && c.Y > 80 && w.CanPlaceStation(c)));
        Rig.Target = new Vector3(kerb.X * 24, 0, kerb.Y * 24);
        Tools.SetTool(Tool.Station);
        await Mouse(kerb, false);
        await Wait(0.3);
        var bondAffordable = Tools.PreviewAffordable;
        await Click(kerb);
        var opened = Asking;
        NewCity(false);
        await Wait(0.5);
        var afterNewCity = Asking;
        _hud.AnswerPay(false);
        Rig.Target = new Vector3(kerb.X * 24, 0, kerb.Y * 24);
        Tools.SetTool(Tool.Station);
        await Wait(0.3);
        await Click(kerb);
        var openedAgain = Asking;
        Host.ReadLocked(w => w.Budget.Bankrupt = true);
        await Wait(0.5);
        GD.Print($"PLAYTEST-PAY2 bondAffordable={bondAffordable} opened={opened},{openedAgain} afterNewCity={afterNewCity} afterBankrupt={Asking}");
        await BulldozeCheck();
        await CopyCheck(dir);
        await ShopCheck(dir);
        GetTree().Quit();
    }

    private async Task CopyOnly(string dir)
    {
        Directory.CreateDirectory(dir);
        _hud.HideStart();
        await Wait(1);
        await CopyCheck(dir);
        GetTree().Quit();
    }

    /// <summary>A block zoned as a ring of shops round homes is picked up with the toolbar button and laid down twice, the second time turned.</summary>
    private async Task CopyCheck(string dir)
    {
        if (Asking) _hud.Answer(false);
        NewCity(true);
        await Wait(0.5);
        // a block of the demo town with nothing hand-placed in it, rezoned as shops all round and homes inside
        const int x0 = DemoCity.WestX;
        var y0 = Grid.Size / 2 - 20;
        Int2 lo = default, hi = default;
        Host.ReadLocked(w =>
        {
            for (var k = 0; k < 64 && lo == default; k++)
            {
                var c = new Int2(x0 + 1 + k % 8 * 5, y0 + 1 + k / 8 * 5);
                var free = true;
                for (var y = 0; y < 4; y++)
                for (var x = 0; x < 4; x++)
                    free &= w.CanZone(c + new Int2(x, y));
                if (free) lo = c;
            }
            hi = lo + new Int2(3, 3);
            w.PaintZone(lo, hi, ZoneType.Commercial, low: true);
            w.PaintZone(lo + new Int2(1, 1), lo + new Int2(2, 2), ZoneType.Residential);
        });
        Rig.Target = new Vector3((x0 + 34) * 24, 0, (lo.Y + 6) * 24);
        Rig.Distance = 1100;
        Rig.Pitch = Mathf.DegToRad(80);
        Rig.Yaw = 0;
        await Wait(0.5);
        await Button(_hud.ToolPoint(Tool.CopyZones), MouseButton.Left);
        var picked = Tools.Tool;
        await Mouse(lo, false);
        await Mouse(lo, true);
        await Mouse(hi, null);
        await Mouse(hi, false);
        await Wait(0.2);
        var holding = Tools.HoldingZones;
        // laid down twice on open land east of the town, the second time a quarter turn round
        Int2 a = new(x0 + 48, lo.Y), b = new(x0 + 48, lo.Y + 8);
        await Mouse(a + new Int2(1, 1), false);
        await Mouse(a + new Int2(1, 1), true);
        await Mouse(a + new Int2(1, 1), false);
        Input.ParseInputEvent(new InputEventKey { Pressed = true, Keycode = Key.R, PhysicalKeycode = Key.R });
        Input.ParseInputEvent(new InputEventKey { Pressed = false, Keycode = Key.R, PhysicalKeycode = Key.R });
        await Mouse(b + new Int2(1, 1), false);
        await Wait(0.3);
        Picture(Path.Combine(dir, "copy-paste.png"));
        await Mouse(b + new Int2(1, 1), true);
        await Mouse(b + new Int2(1, 1), false);
        await Wait(0.5);
        var same = 0;
        var turned = 0;
        Host.ReadLocked(w =>
        {
            for (var y = 0; y < 4; y++)
            for (var x = 0; x < 4; x++)
            {
                var src = Grid.Index(lo.X + x, lo.Y + y);
                var one = Grid.Index(a.X + x, a.Y + y);
                // a quarter turn clockwise: (x, y) goes to (3 - y, x)
                var two = Grid.Index(b.X + 3 - y, b.Y + x);
                if (w.Zones[src] != ZoneType.None && w.Zones[one] == w.Zones[src] && w.LowDensity[one] == w.LowDensity[src]) same++;
                if (w.Zones[src] != ZoneType.None && w.Zones[two] == w.Zones[src] && w.LowDensity[two] == w.LowDensity[src]) turned++;
            }
        });
        Domains.Set(Domain.Shops);
        await Wait(0.5);
        Picture(Path.Combine(dir, "copy-result.png"));
        Domains.Set(Domain.None);
        GD.Print($"PLAYTEST-COPY tool={picked} holding={holding} same={same}/16 turned={turned}/16 after={Tools.Tool}");
        Tools.PutDown();
    }

    /// <summary>Tearing down a park asks first; pressing the confirm button with the mouse removes it.</summary>
    private async Task BulldozeCheck()
    {
        _hud.AnswerPay(false);
        if (Asking) _hud.Answer(false);
        NewCity(false);
        await Wait(0.5);
        var park = new Int2(60, 60);
        Host.ReadLocked(w => { w.Budget.Money = 1_000_000; w.PlaceUtility(park, BuildingKind.LargePark); });
        Rig.Target = new Vector3(park.X * 24, 0, park.Y * 24);
        Rig.Distance = 700;
        Rig.Pitch = Mathf.DegToRad(80);
        await Wait(0.5);
        Tools.SetTool(Tool.Bulldoze);
        await Mouse(park, false);
        await Mouse(park, true);
        await Mouse(park, false);
        await Wait(0.3);
        var asked = Asking;
        await Button(_hud.AskYesPoint(), MouseButton.Left);
        await Wait(0.5);
        var gone = false;
        Host.ReadLocked(w => gone = w.BuildingOn(park) is null);
        GD.Print($"PLAYTEST-BULLDOZE asked={asked} closed={!Asking} gone={gone}");

        // painting another zone over a grown building replaces it
        NewCity(true);
        await Wait(0.5);
        foreach (var (from, tool, low) in new[] { (ZoneType.Residential, Tool.ZoneC, true), (ZoneType.Commercial, Tool.ZoneR, false), (ZoneType.Residential, Tool.IndM, false), (ZoneType.Commercial, Tool.ZoneC, true) })
        {
            Building? old = null;
            // corner shops where a mall stands
            var same = tool == Tool.ZoneC && from == ZoneType.Commercial;
            Host.ReadLocked(w => old = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone == from && (!same || b.Low != low)));
            var at = old!.Cell;
            Rig.Target = new Vector3((at.X + 0.5f) * 24, 0, (at.Y + 0.5f) * 24);
            Rig.Distance = 500;
            Rig.Pitch = Mathf.DegToRad(80);
            await Wait(0.4);
            Tools.SetTool(tool);
            Tools.SetLowDensity(low);
            var far = at + new Int2(old.Size - 1, old.Size - 1);
            await Mouse(at, false);
            await Mouse(at, true);
            await Mouse(far, null);
            await Mouse(far, false);
            await Wait(0.4);
            string now = "";
            Host.ReadLocked(w => now = $"{w.Zones[Grid.Index(at)]}/{(w.BuildingAt[Grid.Index(at)] == old.Id && w.Buildings[old.Id] == old ? "kept" : "gone")}");
            GD.Print($"PLAYTEST-SWAP {from}->{tool}{(low ? ".low" : "")} size={old.Size} lvl={old.Level} now={now}");
        }
    }

    /// <summary>Injected mouse events are in window pixels; the UI and the camera work in the stretched viewport's.</summary>
    private Vector2 ToWindow(Vector2 at) => GetViewport().GetFinalTransform() * at;

    /// <summary>Press and release a mouse button at a point of the screen.</summary>
    private async Task Button(Vector2 at, MouseButton button)
    {
        at = ToWindow(at);
        Input.WarpMouse(at);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        await Wait(0.12);
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, Position = at, GlobalPosition = at });
            await Wait(0.12);
        }
    }

    /// <summary>Move the real cursor to a cell and optionally press/release the left button.</summary>
    private async Task Mouse(Int2 cell, bool? press)
    {
        var world = new Vector3((cell.X + 0.5f) * Grid.CellMeters, 0, (cell.Y + 0.5f) * Grid.CellMeters);
        var screen = ToWindow(Rig.Camera.UnprojectPosition(world));
        Input.WarpMouse(screen);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = screen, GlobalPosition = screen });
        await Wait(0.12);
        if (press is { } p)
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = p, Position = screen, GlobalPosition = screen });
            await Wait(0.12);
        }
    }

    private void SetOverlay(bool on) => Domains.Set(on ? Domain.Roads : Domain.None, 1);

    private Rect2? _spot;
    private Vector4 _spotTint;

    public bool Asking => _hud.Asking;

    /// <summary>A city is being chosen, on the start screen or among the saves: the one behind cannot be touched.</summary>
    public bool Covered => _hud.Covered;

    public void AskPay(MetroQuote quote, Action<bool> yes) => _hud.AskPay(quote, yes);

    public void Ask(string titleKey, string detail, Action yes, string yesKey = "ask.yes", string noKey = "ask.no") => _hud.Ask(titleKey, detail, yes, yesKey: yesKey, noKey: noKey);

    private void ApplyDomain()
    {
        var view = Domains.Active;
        var d0 = Domains.Current;
        _underground.Mode = view?.Pipes ?? 0;
        _buildings.ShowZones = view is not { Crisp: true };
        _bus.Keep(d0 == Domain.Bus);
        _vehicles.Highlight = view?.Highlight ?? 255;
        var d = Domains.Current;
        var all = view is not { Clay: true };
        // a firm without power or water already has that bubble in the plain view, and the middle of a city block never has a street
        _bubbles.Show(p => all && p is not (Bubbles.Problem.CutOff or Bubbles.Problem.Roadless or Bubbles.Problem.Unvisited) || !all && p switch
        {
            Bubbles.Problem.Power => d == Domain.Power,
            Bubbles.Problem.Water => d == Domain.Water,
            Bubbles.Problem.Sewage => d == Domain.Sewage,
            Bubbles.Problem.Trash => d == Domain.Garbage,
            Bubbles.Problem.Jam => d == Domain.Roads,
            Bubbles.Problem.Theft => d == Domain.Police,
            Bubbles.Problem.Protest => d is Domain.Mood or Domain.Homes or Domain.Roads or Domain.Money,
            Bubbles.Problem.Fire => d == Domain.Fire,
            Bubbles.Problem.Coaches => d is Domain.Bus or Domain.Roads,
            Bubbles.Problem.Parking => d is Domain.Parking or Domain.Roads,
            Bubbles.Problem.Abandoned => d is Domain.Homes or Domain.Shops or Domain.Industry,
            Bubbles.Problem.Empty or Bubbles.Problem.Quiet => d == Domain.Shops,
            Bubbles.Problem.Unvisited => view?.Key == "shops.use",
            Bubbles.Problem.Roadless => view?.Key is "homes.use" or "shops.use" or "industry.kind",
            Bubbles.Problem.Unschooled => d is Domain.Homes or Domain.Shops or Domain.Industry,
            Bubbles.Problem.Unstaffed or Bubbles.Problem.Stranded or Bubbles.Problem.CutOff or Bubbles.Problem.IdleLand => d == Domain.Industry,
            _ => false,
        });
    }

    private async Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
}
