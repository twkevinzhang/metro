using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Icon-first HUD: no explanatory text, numbers and shapes only.</summary>
public partial class Hud : CanvasLayer
{
    private Main _main = null!;
    private Label _money = null!, _delta = null!, _pop = null!, _jobs = null!, _clock = null!, _cost = null!, _fps = null!;
    private TextureRect _deltaArrow = null!, _dayIcon = null!;
    private PanelContainer _settings = null!;
    private PanelContainer _bankrupt = null!;
    private DemandBars _demand = null!;
    private PanelContainer _stats = null!, _time = null!, _topRight = null!, _toolbar = null!;
    private Button _gear = null!, _undo = null!;
    private MoneyGraph _graph = null!;
    private Label _eventTakings = null!;
    private HBoxContainer _eventRow = null!;
    /// <summary>Loans a save from before they were done away with may carry.</summary>
    private const int OldLoansAtMost = 3;
    private HBoxContainer _loans = null!, _loanPips = null!, _bonds = null!, _broke = null!;
    private Label _bondDaily = null!, _bondLeft = null!, _brokeDays = null!;
    private readonly Dictionary<(Tool, bool variant), Button> _toolButtons = new();
    private readonly Button[] _speed = new Button[4];
    private float _flash;
    private bool _syncingSliders;

    private StatusCard _card = null!;
    private HudData.BuildingInfo? _selected;
    private Leader _leader = null!;
    private readonly List<(Button button, PanelContainer panel)> _flyouts = new();
    /// <summary>The toolbar button whose tray is open.</summary>
    private Button? _tray;
    /// <summary>The red cross on the domain panel.</summary>
    private Button? _leaveMap;
    private readonly Dictionary<(Tool, bool variant), Button> _cards = new();
    private PanelContainer _domain = null!;
    private VBoxContainer _domainBody = null!;
    private int _domainStats = -1;

    // bus or metro line panel
    private PanelContainer _line = null!;
    private TextureRect _lineKind = null!;
    private bool _lineMetro;
    /// <summary>The kind of line and the language its labels are written for.</summary>
    private (bool Metro, int Language)? _lineSaid;
    private Label _lineTitle = null!, _lineFleet = null!, _lineRushName = null!;
    private Control _lineFleetRow = null!, _lineRushRow = null!, _lineLoadRow = null!, _lineUpkeepRow = null!;
    private ColorRect _lineSwatch = null!;
    private TextureRect _lineBroken = null!;
    private HSlider _lineBuses = null!, _lineRush = null!;
    private Button _lineDelete = null!;
    private Label _lineBusCount = null!, _lineRushCount = null!, _lineRiders = null!, _lineWaiting = null!, _lineLoadPct = null!, _lineHeadway = null!, _lineUpkeep = null!;
    private ProgressBar _lineLoad = null!;
    private StopBars _lineStops = null!;
    private int _lineId = -1;
    private VBoxContainer _lineBooks = null!;
    private Label _lineIncome = null!, _lineCost = null!, _lineNet = null!, _lineEvenText = null!;
    private ProgressBar _lineEven = null!;
    /// <summary>The train slider is being dragged; the question comes when it is let go.</summary>
    private bool _draggingTrains;
    private int _lineTrains;


    public override void _Ready()
    {
        _main = GetParent<Main>();
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = MakeTheme() };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);
        Settings.Changed += ApplyTexts;

        // all that belongs to a city being played, out of sight until one is
        _city = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _city.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_city);
        if (TouchMode.On) BuildTouch(root);
        BuildTopLeft(_city);
        BuildJump(_city);
        BuildWants(_city);
        BuildAdviser(_city);
        BuildToolbar(_city);
        BuildDomain(_city);
        BuildPay(_city);
        BuildMilestone(_city);
        BuildInspector(_city);
        BuildLine(_city);
        BuildBankrupt(_city);
        BuildStart(root);
        BuildTopRight(root);
        BuildSettings(root);
        BuildSaves(root);
        BuildAsk(root);
        foreach (var p in new[] { _jump, _wants, _domain, _settings, _card, _line, _ask, _pay }) Fold(p);

        _cost = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _cost.AddThemeFontSizeOverride("font_size", 18);
        _cost.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
        _cost.AddThemeConstantOverride("outline_size", 6);
        _city.AddChild(_cost);
        BuildCurtain(root);
        ShowStart();
    }

    public override void _ExitTree() => Settings.Changed -= ApplyTexts;

    // ---------- text ----------
    private readonly List<Action> _texts = new();
    private int _language = -1;

    /// <summary>Run now and again whenever the language changes.</summary>
    private void Localized(Action set)
    {
        _texts.Add(set);
        set();
    }

    /// <summary>Hovering <paramref name="c"/> names it (and says what it does, when the text table has a ".d" line for it).</summary>
    private void Tip(Control c, string key)
    {
        if (c.MouseFilter == Control.MouseFilterEnum.Ignore) c.MouseFilter = Control.MouseFilterEnum.Stop;
        Localized(() => c.TooltipText = L10n.Tip(key));
    }

    private void ApplyTexts()
    {
        if (_language == Settings.Language) return;
        _language = Settings.Language;
        foreach (var set in _texts) set();
    }

    /// <summary>The engine's own font for Latin and digits, the system's Chinese font behind it; dark rounded tooltips.</summary>
    private static Theme MakeTheme()
    {
        var cjk = new SystemFont { FontNames = ["PingFang TC", "Microsoft JhengHei UI", "Microsoft JhengHei", "Noto Sans CJK TC", "Noto Sans TC", "Heiti TC"] };
        var font = new FontVariation { BaseFont = ThemeDB.FallbackFont, Fallbacks = [Web.Cjk() ?? cjk] };
        var theme = new Theme { DefaultFont = font };
        var tip = Panel(0.96f);
        tip.ContentMarginLeft = tip.ContentMarginRight = 10;
        tip.ContentMarginTop = tip.ContentMarginBottom = 6;
        tip.CornerRadiusTopLeft = tip.CornerRadiusTopRight = tip.CornerRadiusBottomLeft = tip.CornerRadiusBottomRight = 8;
        tip.ShadowSize = 0;
        theme.SetStylebox("panel", "TooltipPanel", tip);
        theme.SetColor("font_color", "TooltipLabel", new Color(0.93f, 0.95f, 0.98f));
        theme.SetFontSize("font_size", "TooltipLabel", 15);
        theme.SetFont("font", "TooltipLabel", font);
        return theme;
    }

    // ---------- helpers ----------
    private readonly StyleBoxFlat _whyBack = Panel(0.83f);

    /// <summary>What makes way for the thing in hand: three names at most, and how many buildings are left over.</summary>
    private static string Replaces(IReadOnlyList<(string Name, int Count)> gone)
    {
        const int most = 3;
        var names = gone.Take(most).Select(g => L10n.T(g.Name) + (g.Count > 1 ? $" ×{g.Count}" : ""));
        var text = string.Format(L10n.T("replaces"), string.Join(L10n.T("list.and"), names));
        return gone.Count > most ? $"{text} +{gone.Skip(most).Sum(g => g.Count)}" : text;
    }

    internal static StyleBoxFlat Panel(float alpha = 0.75f) => new()
    {
        BgColor = new Color(0.07f, 0.09f, 0.12f, alpha),
        CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
        ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8,
    };

    private static PanelContainer NewPanel(Control parent, float alpha = 0.75f)
    {
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        p.AddThemeStyleboxOverride("panel", Panel(alpha));
        parent.AddChild(p);
        return p;
    }

    internal static Label NewLabel(Control parent, int size = 18, Color? color = null)
    {
        var l = new Label { VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", size);
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        parent.AddChild(l);
        return l;
    }

    internal static TextureRect NewIcon(Control parent, string name, int px = 22, Color? tint = null)
    {
        var t = new TextureRect
        {
            Texture = Icons.Texture(name, px * 2, tint),
            CustomMinimumSize = new Vector2(px, px),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        parent.AddChild(t);
        return t;
    }

    internal static Button NewButton(Control parent, string icon, Color? tint = null, int px = 26, bool toggle = false)
    {
        var b = new Button
        {
            Icon = Icons.Texture(icon, px * 2, tint),
            ExpandIcon = true,
            CustomMinimumSize = new Vector2(px + 20, px + 18),
            ToggleMode = toggle,
            FocusMode = Control.FocusModeEnum.None,
            IconAlignment = HorizontalAlignment.Center,
        };
        Dress(b);
        Lighten(b, px);
        parent.AddChild(TouchMode.Fit(b));
        return b;
    }

    /// <summary>A button with words on it and no picture, dressed like the others.</summary>
    internal static Button NewTextButton(Control parent, int size = 15, bool toggle = false)
    {
        var b = new Button { ToggleMode = toggle, FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", size);
        Dress(b);
        parent.AddChild(TouchMode.Fit(b));
        return b;
    }

    /// <summary>What is switched on, or open.</summary>
    private static readonly Color Chosen = new(0.3f, 0.6f, 1f, 0.45f);

    private static void Dress(Button b)
    {
        var normal = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.04f), CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9, ContentMarginLeft = 9, ContentMarginRight = 9, ContentMarginTop = 8, ContentMarginBottom = 8 };
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(1, 1, 1, 0.14f);
        var pressed = (StyleBoxFlat)normal.Duplicate();
        pressed.BgColor = Chosen;
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", pressed);
        b.AddThemeStyleboxOverride("hover_pressed", pressed);
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }

    private static string Fmt(long v) => v.ToString("#,0");

    private static readonly (string key, Color color)[] DemandRows =
    [
        ("ZoneR.high", Palette.ZoneR), ("ZoneC.low", Palette.ZoneC.Lightened(0.45f)), ("ZoneC.high", Palette.ZoneC),
        (IndustryPanel.KeyOf(IndustryKind.Manufacturing), Palette.Industry(IndustryKind.Manufacturing)),
        (IndustryPanel.KeyOf(IndustryKind.Logistics), Palette.Industry(IndustryKind.Logistics)),
        (IndustryPanel.KeyOf(IndustryKind.Electronics), Palette.Industry(IndustryKind.Electronics)),
        (IndustryPanel.KeyOf(IndustryKind.Headquarters), Palette.Industry(IndustryKind.Headquarters)),
    ];
    private readonly float[] _demandNow = new float[7];

    /// <summary>Who wants to come: residents, shops and each kind of firm, above the line keen, below it staying away.</summary>
    private void UpdateDemand(HudData d)
    {
        _demandNow[0] = d.DemandR;
        _demandNow[1] = d.DemandCorner;
        _demandNow[2] = d.DemandC;
        for (var k = 1; k <= 4; k++) _demandNow[k + 2] = d.DemandKind[k];
        if (!_demand.Set(_demandNow, DemandRows)) return;
        var lines = new string[DemandRows.Length];
        for (var i = 0; i < lines.Length; i++) lines[i] = $"{L10n.T(DemandRows[i].key)}  {Percent(_demandNow[i])}";
        _demand.TooltipText = string.Join("\n", lines);
        ShowWants();
    }

    // ---------- layout ----------
    private void BuildTopLeft(Control root)
    {
        var p = _stats = NewPanel(root);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        p.AddChild(row);
        p.AddThemeStyleboxOverride("panel", Strip());
        void Both(Control icon, Control label, string key)
        {
            // the click belongs to the door behind them
            icon.MouseFilter = label.MouseFilter = Control.MouseFilterEnum.Pass;
            Tip(icon, key);
            Tip(label, key);
        }
        var purse = Door(row, "open.money", () => Toggle(Domain.Money), () => Shows(Domain.Money));
        Both(NewIcon(purse, "coin", TouchMode.On ? 18 : 20, new Color(1f, 0.82f, 0.3f)), _money = NewLabel(purse, TouchMode.On ? 18 : 21), "money");
        Both(_deltaArrow = NewIcon(purse, "arrowUp", 14, Palette.Good), _delta = NewLabel(purse, 15), "delta");
        // how much is told by the panel of the money
        _delta.Visible = !TouchMode.On;
        row.AddChild(Divider());
        var town = Door(row, "open.people", () => Toggle(Domain.People), () => Shows(Domain.People));
        Both(NewIcon(town, "people", TouchMode.On ? 17 : 19), _pop = NewLabel(town, TouchMode.On ? 16 : 18), "pop");
        BuildMoodDoor(row);
        Both(NewIcon(town, "job", 18), _jobs = NewLabel(town, 16, new Color(0.8f, 0.85f, 0.9f)), "jobs");
        if (TouchMode.On) ThinStrip(town);
        row.AddChild(Divider());
        var wants = Door(row, "open.demand", () => OpenOrShut(_wants), () => OnScreen(_wants));
        _demand = new DemandBars { CustomMinimumSize = TouchMode.On ? new Vector2(56, 24) : new Vector2(98, 30), MouseFilter = Control.MouseFilterEnum.Pass, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        wants.AddChild(_demand);

        var t = _time = NewPanel(root);
        var trow = new HBoxContainer();
        trow.AddThemeConstantOverride("separation", TouchMode.On ? 0 : 6);
        t.AddChild(trow);
        t.AddThemeStyleboxOverride("panel", TouchMode.On ? Low(TimeInset, 8) : Strip());
        var watch = Door(trow, "open.jump", () => OpenOrShut(_jump), () => OnScreen(_jump), () => Settings.TimeJump);
        _dayIcon = NewIcon(watch, "sun", TouchMode.On ? 17 : 20, new Color(1f, 0.85f, 0.4f));
        if (TouchMode.On) ClockInOneLine(watch);
        else
        {
            _clock = NewLabel(watch, 18);
            _clock.CustomMinimumSize = new Vector2(180, 0);
        }
        Both(_dayIcon, _clock, "clock");
        var names = new[] { "pause", "play1", "play2", "play3" };
        var group = new ButtonGroup();
        for (var i = 0; i < 4; i++)
        {
            var speed = (GameSpeed)i;
            _speed[i] = NewButton(trow, names[i], px: 16, toggle: true);
            if (TouchMode.On) Shrink(_speed[i], 10, TimeInset + 4);
            _speed[i].ButtonGroup = group;
            _speed[i].Pressed += () => _main.SetSpeed(TouchMode.On ? NextSpeed(speed) : speed);
            Tip(_speed[i], names[i]);
        }
        _speed[1].ButtonPressed = true;
    }

    private readonly Dictionary<string, Control> _doors = new();
    private readonly Dictionary<string, DoorLight> _lights = new();

    /// <summary>The ground of a door: blue while what it opens is on screen, pale under the mouse.</summary>
    private sealed class DoorLight(StyleBoxFlat face, Func<bool> open)
    {
        public bool Under;
        public bool Lit { get; private set; }

        public void Refresh()
        {
            Lit = open();
            var color = Lit ? Chosen : new Color(1, 1, 1, Under ? 0.14f : 0);
            if (face.BgColor != color) face.BgColor = color;
        }
    }

    /// <summary>A panel that is open and not put out of sight by another.</summary>
    private static bool OnScreen(Control panel) => panel.IsVisibleInTree() && panel.Position.X >= 0;

    private bool Shows(Domain d) => _main.Domains.Current == d && OnScreen(_domain);

    /// <summary>Figures that open something when clicked, lit while it is open.</summary>
    private HBoxContainer Door(Control parent, string name, Action open, Func<bool> isOpen, Func<bool>? works = null)
    {
        var face = new StyleBoxFlat
        {
            BgColor = new Color(1, 1, 1, 0),
            CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
            ContentMarginLeft = 5, ContentMarginRight = 5,
        };
        // the strip is drawn lower than what a finger can press of it
        if (TouchMode.On) face.ExpandMarginTop = face.ExpandMarginBottom = -(_stats.IsAncestorOf(parent) ? StripInset : TimeInset) - 3;
        var light = _lights[name] = new DoorLight(face, isOpen);
        var door = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        door.AddThemeStyleboxOverride("panel", face);
        bool Works() => works?.Invoke() ?? true;
        if (!TouchMode.On) door.MouseEntered += () =>
        {
            door.MouseDefaultCursorShape = Works() ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow;
            light.Under = Works();
        };
        door.MouseExited += () => light.Under = false;
        OnTap(door, () =>
        {
            if (Works()) open();
        });
        parent.AddChild(TouchMode.Fit(door));
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Pass };
        row.AddThemeConstantOverride("separation", 8);
        door.AddChild(row);
        _doors[name] = door;
        return row;
    }

    internal Vector2 DoorPoint(string name) => _doors[name].GetGlobalRect().GetCenter();

    /// <summary>Opens a map that has no tools, or leaves it when it is the one on screen.</summary>
    private void Toggle(Domain d)
    {
        var leave = _main.Domains.Current == d;
        _main.Tools.SetTool(Tool.Inspect);
        if (!leave) _main.Domains.Set(d);
    }

    private void BuildTopRight(Control root)
    {
        var p = _topRight = NewPanel(root);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", TouchMode.On ? 0 : 8);
        p.AddChild(row);
        p.AddThemeStyleboxOverride("panel", TouchMode.On ? Disc(CornerInset, 20) : Strip());
        _fps = NewLabel(row, 17, new Color(0.8f, 0.85f, 0.9f));
        _fps.CustomMinimumSize = new Vector2(64, 0);
        _fps.HorizontalAlignment = HorizontalAlignment.Center;
        Tip(_fps, "fps");
        _undo = NewButton(row, "undo");
        _undo.AddThemeColorOverride("icon_disabled_color", new Color(1, 1, 1, 0.3f));
        _undo.Pressed += () => _main.Tools.StepBack();
        // a finger leaves the button without a word
        if (!TouchMode.On) _undo.MouseEntered += () => _main.Tools.ShowsUndo = true;
        _undo.MouseExited += () => _main.Tools.ShowsUndo = false;
        Tip(_undo, "undo");
        var mute = _mute = NewButton(row, Settings.Muted ? "muted" : "sound");
        mute.Pressed += () =>
        {
            Settings.SetMuted(!Settings.Muted);
            mute.Icon = Icons.Texture(Settings.Muted ? "muted" : "sound", 52);
        };
        var gear = _gear = NewButton(row, "gear", toggle: true);
        gear.Pressed += () => OpenOrShut(_settings);
        var save = _saveButton = NewButton(row, "save");
        save.Pressed += () => _main.SaveCity();
        var load = _loadButton = NewButton(row, "load");
        load.Pressed += OpenSaves;
        if (TouchMode.On) foreach (var b in new[] { _undo, gear }) Shrink(b, CornerInset, CornerInset, 20);
        Tip(mute, "mute");
        Tip(gear, "gear");
        Tip(save, "save");
        Tip(load, "load");
    }

    private void BuildToolbar(Control root)
    {
        var p = _toolbar = NewPanel(root);
        Container row = TouchMode.On ? Columns(ToolsAcross, 0) : new HBoxContainer();
        if (!TouchMode.On) row.AddThemeConstantOverride("separation", 2);
        p.AddChild(row);
        p.AddThemeStyleboxOverride("panel", Tight());
        Fold(p);
        var group = new ButtonGroup();
        void Gap()
        {
            if (!TouchMode.On) row.AddChild(new Control { CustomMinimumSize = new Vector2(12, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
        }
        void Add(Tool t, string icon, Color? tint = null)
        {
            var b = NewButton(row, icon, tint, 28, toggle: true);
            b.ButtonGroup = group;
            b.Pressed += () =>
            {
                if (t == Tool.Inspect) _main.Tools.PutAway();
                else _main.Tools.SetTool(t);
            };
            _toolButtons[(t, false)] = b;
            Tip(b, t.ToString());
            _faces[(t, false)] = (Icons.Texture(icon, 72, tint), t.ToString());
        }
        // one toolbar button that opens a tray of things to choose from: a picture of each, its name and price
        Container Tray(string icon, Color tint, string key, params Pick[] items)
        {
            Container frow = TouchMode.On ? Columns(items.Length > 3 ? 2 : 1, 0) : new HBoxContainer();
            if (!TouchMode.On) frow.AddThemeConstantOverride("separation", 8);
            TrayOf(icon, tint, key, frow, _ => frow, items);
            return frow;
        }
        void TrayOf(string icon, Color tint, string key, Container frow, Func<Pick, Container> holder, Pick[] items)
        {
            var g = NewButton(row, icon, tint, 28, toggle: true);
            g.ButtonGroup = group;
            Tip(g, key);
            var fly = NewPanel(root);
            fly.Visible = false;
            fly.AddChild(frow);
            fly.AddThemeStyleboxOverride("panel", Tight());
            var cards = new ButtonGroup();
            foreach (var item in items)
            {
                var card = NewCard(holder(item), item, tint);
                card.ButtonGroup = cards;
                card.Pressed += () =>
                {
                    if (item.Tool == Tool.TakeMetro)
                    {
                        _main.Tools.AskMetro();
                        return;
                    }
                    if (item.Low is { } low && _main.Tools.LowDensity != low) _main.Tools.SetLowDensity(low);
                    if (item.Raised is { } raised) _main.Tools.SetRaised(raised);
                    _main.Tools.SetTool(item.Tool);
                };
                _toolButtons[(item.Tool, item.Variant)] = g;
                _cards[(item.Tool, item.Variant)] = card;
                _faces[(item.Tool, item.Variant)] = (Icons.Texture(item.Icon ?? icon, 72, tint), item.Key);
            }
            g.Pressed += () =>
            {
                // look around first: the choices and the map open, nothing is picked yet; a second press closes the choices
                if (fly.Visible)
                {
                    _main.Tools.PutAway();
                    return;
                }
                _tray = g;
                _main.Tools.Browse(Domains.Of(items[0].Tool));
            };
            _flyouts.Add((g, fly));
            Fold(fly);
            _trayDomains[fly] = Domains.Of(items[0].Tool);
        }
        Pick P(Tool t) => new(t, (ToolController.Placed(t)?.ToString()) ?? t.ToString());
        var learn = new Color(0.72f, 0.6f, 1f);
        var leaf = new Color(0.5f, 0.85f, 0.45f);
        var rail = new Color(0.45f, 0.75f, 1f);
        var road = new Color(0.9f, 0.92f, 0.96f);

        Pick R(Tool t) => new(t, t.ToString(), t.ToString().ToLowerInvariant(), Specs.InterchangeCost(ToolController.Shape(t)!.Value));

        Pick Round(Tool t) => new(t, t.ToString(), t.ToString().ToLowerInvariant(), Specs.RoundaboutCost(ToolController.Circle(t)!.Value));

        Add(Tool.Inspect, "inspect");
        // the cross puts a tool down there
        _toolButtons[(Tool.Inspect, false)].Visible = !TouchMode.On;
        Gap();
        Pick Lay(Tool t, int lanes, bool raised) =>
            new(t, (raised ? "Deck." : "") + t, t.ToString().ToLowerInvariant(), Specs.RoadCostPer2Lanes * (lanes / 2) * (raised ? SimWorld.DeckCostFactor : 1), PerCell: true, Raised: raised);
        Pick[] Lanes(bool raised) => [Lay(Tool.Road2, 2, raised), Lay(Tool.Road4, 4, raised), Lay(Tool.Road6, 6, raised), Lay(Tool.OneWay, SimWorld.OneWayLanes, raised)];
        Pick Slope(bool down) => new(Tool.Ramp, down ? "Ramp.down" : "Ramp.up", down ? "rampDown" : "rampUp", Specs.RoadCostPer2Lanes * SimWorld.DeckCostFactor * Ramp.Length, Raised: down);
        Tray("road4", road, "Streets", [.. Lanes(false), new Pick(Tool.Crosswalk, "Crosswalk", "crosswalk", SimWorld.CrosswalkCost), new Pick(Tool.Walkway, "Walkway", "walkway", Specs.RoadCostPer2Lanes, PerCell: true), new Pick(Tool.Footbridge, "Footbridge", "footbridge", SimWorld.FootbridgeCost), new Pick(Tool.Arterial, "Arterial", "arterial", SimWorld.ArterialCost), Round(Tool.SmallRoundabout), Round(Tool.LargeRoundabout)]);
        var decks = Tray("deck", road, "Decks", [.. Lanes(true), Slope(down: false), Slope(down: true)]);
        Tray("diamond", road, "Interchanges", R(Tool.Diamond), R(Tool.Roundabout), R(Tool.Trumpet), R(Tool.Cloverleaf));
        var turn = _turn = NewButton(decks, "turn", road, 34);
        turn.CustomMinimumSize = new Vector2(84, 128);
        turn.VerticalIconAlignment = VerticalAlignment.Top;
        turn.AddThemeConstantOverride("icon_max_width", 44);
        turn.AddThemeFontSizeOverride("font_size", 15);
        turn.Pressed += () => _main.Tools.TurnRamp();
        Tip(turn, "Turn");
        Localized(() => turn.Text = L10n.T("Turn"));
        void Usable()
        {
            turn.Visible = !TouchMode.On;
            turn.Disabled = _main.Tools.Tool != Tool.Ramp;
            turn.Modulate = new Color(1, 1, 1, turn.Disabled ? 0.35f : 1);
        }
        Usable();
        _main.Tools.ToolChanged += _ => Usable();
        Gap();
        Tray("zoneR", Palette.ZoneR, "ZoneR", new Pick(Tool.ZoneR, "ZoneR.high", "density"));
        Tray("zoneC", Palette.ZoneC, "ZoneC", new(Tool.ZoneC, "ZoneC.high", "density", Low: false), new(Tool.ZoneC, "ZoneC.low", "zoneC", Low: true));
        Pick I(Tool t) => new(t, t.ToString(), Cost: IndustrySpecs.PrepCost(ToolController.Kind(t)), PerCell: true);
        Tray("zoneI", Palette.ZoneI, "Industry", I(Tool.IndM), I(Tool.IndL), I(Tool.IndE), I(Tool.IndH));
        Gap();
        Tray("power", Palette.Power, "Power", P(Tool.Power));
        Tray("water", Palette.Water, "Water", P(Tool.Water));
        Tray("sewage", Palette.Sewage, "Sewage", P(Tool.Sewage));
        Tray("garbage", Palette.Garbage, "Dump", P(Tool.Dump));
        Gap();
        Tray("university", learn, "Education", P(Tool.School1), P(Tool.School2), P(Tool.University));
        Tray("parkL", leaf, "Parks", P(Tool.ParkS), P(Tool.ParkL), P(Tool.Playground), P(Tool.Sports), P(Tool.Amusement));
        Tray("parking", Palette.Parking, "Parking", P(Tool.CarPark), P(Tool.ParkingGarage), P(Tool.ServicePoint));
        Gap();
        Tray("police", new Color(0.55f, 0.72f, 1f), "Police", P(Tool.Police));
        Tray("fire", new Color(1f, 0.55f, 0.3f), "Fire", P(Tool.Fire));
        Tray("clinic", new Color(0.4f, 0.85f, 0.75f), "Health", P(Tool.Clinic));
        foreach (var (tool, key) in new[] { (Tool.Police, "Police"), (Tool.Fire, "Fire"), (Tool.Clinic, "Health"), (Tool.School1, "Education") })
            _calls.Add(new Call(ToolController.Placed(tool)!.Value, key, _toolButtons[(tool, false)], NewDot(_toolButtons[(tool, false)])));
        Gap();
        var metro = Tray("metro", rail, "Metro", P(Tool.Station), new(Tool.MetroLine, "MetroLine", "metroLine", MetroNetwork.LineCostPerCell, PerCell: true));
        var bus = Tray("bus", Palette.Bus, "Bus", P(Tool.BusDepot), P(Tool.CoachTerminal), P(Tool.BusStop), new(Tool.BusLine, "BusLine", "busLine"), new(Tool.BusLane, "BusLane", "busLane", BusNetwork.LaneCostPerCell, PerCell: true));
        (_lineChoice ?? metro).AddChild(_metroLink = new LinkRow(_main.Tools, bus: false, id => _main.DeleteLine(id, metro: true)));
        (_lineChoice ?? bus).AddChild(_busLink = new LinkRow(_main.Tools, bus: true, id => _main.DeleteLine(id)));
        _metroButton = _toolButtons[(Tool.Station, false)];
        _metroTray = metro;
        BuildCredit(metro);
        Localized(LinkTips);
        Gap();
        Events(row, root, group);
        BuildStages((holder, frow, items) => TrayOf("signature", SignatureTint, "Signature", frow, holder, items));
        Gap();
        Add(Tool.Bulldoze, "bulldoze", new Color(1f, 0.55f, 0.45f));
        Add(Tool.CopyZones, "copy", new Color(0.6f, 0.85f, 1f));
        _toolButtons[(Tool.Inspect, false)].ButtonPressed = true;
    }

    private Button _turn = null!;
    private LinkRow _metroLink = null!, _busLink = null!;
    internal LinkRow LinkButtons(bool bus) => bus ? _busLink : _metroLink;

    private EventPanel _events = null!;
    private PanelContainer _eventTray = null!;
    internal EventPanel EventTray => _events;
    private EventPins _eventPins = null!;
    private PanelContainer _eventsSoon = null!;
    private HBoxContainer _eventsSoonRow = null!;
    private string _soon = "";
    private readonly HashSet<Booking> _bookings = [];
    private PanelContainer _eventChip = null!;
    private Label _eventChipText = null!;
    private TextureRect _eventChipIcon = null!;

    /// <summary>The toolbar button of events and its tray. Nothing is built with it: an event is held at a place that stands already.</summary>
    private void Events(Control row, Control root, ButtonGroup group)
    {
        var open = NewButton(row, "event", EventPanel.Tint, 28, toggle: true);
        open.ButtonGroup = group;
        Tip(open, "Events");
        var fly = NewPanel(root);
        fly.Visible = false;
        _events = new EventPanel(
            picked: () => _main.Tools.SetTool(Tool.Event),
            dropped: () => _main.Tools.Browse(Domain.Events),
            send: command => _main.Host.Enqueue(command),
            look: LookAtVenue);
        _eventPins = new EventPins();
        root.AddChild(_eventPins);
        // on the map: every panel goes over it
        root.MoveChild(_eventPins, 0);
        _eventsSoon = NewPanel(root);
        _eventsSoonRow = new HBoxContainer();
        _eventsSoon.AddChild(_eventsSoonRow);
        _eventTray = fly;
        fly.AddChild(_events);
        Fold(fly);
        _toolButtons[(Tool.Event, false)] = open;
        _faces[(Tool.Event, false)] = (Icons.Texture("event", 72, EventPanel.Tint), "Events");
        open.Pressed += () =>
        {
            if (fly.Visible)
            {
                _main.Tools.PutAway();
                return;
            }
            _tray = open;
            _main.Tools.Browse(Domain.Events);
        };
        _flyouts.Add((open, fly));
        _trayDomains[fly] = Domain.Events;

        // while an event is on, a chip over its venue counts who has got in
        _eventChip = NewPanel(root, 0.83f);
        _eventChip.Visible = false;
        _eventChip.MouseFilter = Control.MouseFilterEnum.Ignore;
        var chip = new HBoxContainer();
        chip.AddThemeConstantOverride("separation", 6);
        _eventChip.AddChild(chip);
        _eventChipIcon = NewIcon(chip, "music", 18, EventPanel.Tint);
        _eventChipText = NewLabel(chip, 15);
    }

    private void LookAtVenue(Int2 cell, int size)
    {
        _main.Rig.Target = CivicRenderer.Center(cell, size) with { Y = 0 };
        _main.Rig.Distance = Math.Min(_main.Rig.Distance, 700);
    }

    /// <summary>What came of the order: an event that was booked is paid for in plain sight and shines wherever it is listed.</summary>
    private void AnswerBooking(HudData d)
    {
        foreach (var e in d.Events)
            if (e is SimEvent.NotEnoughMoney or SimEvent.Invalid) _events.Refused();
            else if (e == SimEvent.EventBooked)
                foreach (var b in d.Booked)
                {
                    if (_bookings.Contains(b)) continue;
                    _events.Taken(b);
                    _eventPins.Welcome(b);
                    Spend(EventSpecs.Fee(b.Kind, b.Size));
                }
        _bookings.Clear();
        _bookings.UnionWith(d.Booked);
    }

    /// <summary>A sum floats down from the purse and fades.</summary>
    private void Spend(long sum)
    {
        var l = NewPanel(_stats.GetParent<Control>(), 1);
        l.MouseFilter = Control.MouseFilterEnum.Ignore;
        NewLabel(l, 22, EventPanel.Tint).Text = $"−{Fmt(sum)}";
        var from = _money.GlobalPosition + new Vector2(0, _money.Size.Y - 6);
        l.Position = from;
        var tween = l.CreateTween();
        tween.TweenProperty(l, "position", from + new Vector2(0, 26), 0.5f).SetEase(Tween.EaseType.Out);
        tween.TweenInterval(1.4);
        tween.TweenProperty(l, "modulate:a", 0f, 0.6f);
        tween.TweenCallback(Callable.From(l.QueueFree));
    }

    /// <summary>What is coming up, in the corner on every map; a click leads to where it will be.</summary>
    private void ShowSoon(HudData d)
    {
        var key = $"{Settings.Language};{d.Day};{string.Join(',', d.Booked)}";
        // the settings open in the same corner
        _eventsSoon.Visible = d.Booked.Count > 0 && !_settings.Visible;
        if (key == _soon) return;
        _soon = key;
        foreach (var c in _eventsSoonRow.GetChildren())
        {
            _eventsSoonRow.RemoveChild(c);
            c.QueueFree();
        }
        for (var i = 0; i < d.Booked.Count; i++)
        {
            var (b, at) = (d.Booked[i], i);
            var chip = NewButton(_eventsSoonRow, EventPanel.Icon(b.Kind), EventPanel.Tint, 18);
            (chip.ExpandIcon, chip.IconAlignment, chip.Text, chip.TooltipText) = (false, HorizontalAlignment.Left, EventPanel.Until(b, d.Day), $"{EventPanel.Name(b.Kind, b.Size)}  {L10n.Date(b.Day + 1)} {L10n.Weekday(b.Day + 1)}");
            chip.AddThemeFontSizeOverride("font_size", 15);
            chip.AddThemeConstantOverride("icon_max_width", 18);
            chip.Pressed += () =>
            {
                if (at < d.BookedAt.Count && d.BookedAt[at] is { } lot) LookAtVenue(lot.Cell, lot.Size);
                else _main.Tools.Browse(Domain.Events);
            };
        }
    }

    private void ShowEvents(HudData d)
    {
        AnswerBooking(d);
        _events.Show(d);
        ShowSoon(d);
        _eventPins.Show(d, _main.Rig.Camera);
        LockEvents(d);
        _eventChip.Visible = d.EventOn is not null && d.EventAt is not null;
        if (d.EventOn is not { } on || d.EventAt is not { } at) return;
        _eventChipIcon.Texture = Icons.Texture(EventPanel.Icon(on.Kind), 36, EventPanel.Tint);
        _eventChipText.Text = $"{d.EventAdmitted:#,0} / {d.EventPlanned:#,0}";
        _eventChip.Size = Vector2.Zero;
        var world = CivicRenderer.Center(at.Cell, at.Size) + Vector3.Up * 60;
        var cam = _main.Rig.Camera;
        _eventChip.Visible = !cam.IsPositionBehind(world);
        _eventChip.Position = cam.UnprojectPosition(world) - new Vector2(_eventChip.Size.X / 2, _eventChip.Size.Y);
    }

    /// <summary>Events are grey until the city has a place to hold them at; what an older city has booked can still be looked up.</summary>
    private void LockEvents(HudData d)
    {
        var button = _toolButtons[(Tool.Event, false)];
        var shut = d.EventVenue is null && !d.EventVenueCutOff && d.Booked.Count == 0;
        if (button.Disabled == shut) return;
        button.Disabled = shut;
        button.Modulate = new Color(1, 1, 1, shut ? 0.35f : 1);
        button.TooltipText = EventsTip(shut);
        if (shut && _eventTray.Visible) _main.Tools.PutAway();
    }

    private static string EventsTip(bool shut) => shut ? $"{L10n.T("Events")}\n{L10n.T("Events.locked")}" : L10n.Tip("Events");

    /// <summary>A toolbar button that shows a red dot while too many people are out of reach of its service.</summary>
    private sealed record Call(BuildingKind Service, string Key, Button Button, Control Dot);
    private readonly List<Call> _calls = [];

    private static Panel NewDot(Button on)
    {
        var dot = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        dot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(1f, 0.23f, 0.2f), BorderColor = new Color(0.08f, 0.09f, 0.11f), CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2, AntiAliasing = true,
        });
        on.AddChild(dot);
        dot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        (dot.OffsetLeft, dot.OffsetRight, dot.OffsetTop, dot.OffsetBottom) = TouchMode.On ? (-22, -8, 8, 22) : (-15, -1, 1, 15);
        return dot;
    }

    private void RefreshCalls(HudData d)
    {
        foreach (var c in _calls)
        {
            var share = d.LeftOut[c.Service];
            c.Dot.Visible = share > CivicSpecs.LeftOutTolerated;
            var tip = L10n.Tip(c.Key) + (c.Dot.Visible ? "\n" + (d.Short[c.Service] is > 0 and var more ? string.Format(L10n.T("short." + c.Service), more) : string.Format(L10n.T("leftOut." + c.Service), Mathf.RoundToInt(share * 100))) : "");
            if (c.Button.TooltipText != tip) c.Button.TooltipText = tip;
        }
    }
    internal Vector2 TurnPoint => _turn.GetGlobalRect().GetCenter();

    /// <summary>One choice in a tray. No icon: the tool places a building and the card shows its model. Low: corner shops, not malls. Raised: whether it builds on the elevated level, or leads down from it.</summary>
    private sealed record Pick(Tool Tool, string Key, string? Icon = null, int Cost = -1, bool PerCell = false, bool? Low = null, bool? Raised = null)
    {
        /// <summary>Tells the two cards of one tool apart (<see cref="ToolController.Variant"/>).</summary>
        public bool Variant => Low ?? Raised ?? false;
    }

    /// <summary>A tray card: the model itself (or the tool's icon), its name, what it costs to build and to run.</summary>
    private Button NewCard(Control parent, Pick pick, Color tint)
    {
        var tool = pick.Tool;
        var kind = ToolController.Placed(tool);
        var key = pick.Key;
        var industry = ToolController.Kind(tool);
        var cost = pick.Icon is not null || industry != IndustryKind.None ? pick.Cost : kind is { } k ? Specs.UtilityCost(k) : BusNetwork.StopCost;
        long Upkeep() => kind is { } u ? Specs.UtilityUpkeep(u, _upkeepFactor)
            : (long)Math.Round(_upkeepFactor * (industry != IndustryKind.None ? IndustrySpecs.CellUpkeep(industry) : ToolController.Shape(tool) is { } shape ? Specs.InterchangeUpkeep(shape) : ToolController.Circle(tool) is { } size ? Specs.RoundaboutUpkeep(size) : 0));
        var picture = pick.Icon is { } icon ? Icons.Texture(icon, 128, tint)
            : kind is { } m ? Thumbs.Of(this, Models.Build(m), Specs.Size(m) * Grid.CellMeters, new Vector2I(296, 216))
            : industry != IndustryKind.None ? Thumbs.Of(this, _main.Portrait(industry, (byte)(industry == IndustryKind.Headquarters ? 1 : 2), 22), 30, new Vector2I(296, 216))
            : Thumbs.Of(this, BusRenderer.Shelter(), 6.4f, new Vector2I(296, 216));
        // the choices of a stage are all alike in size
        var staged = kind is { } mark && Specs.IsSignature(mark) || tool is Tool.TakeMetro or Tool.OwnHighway;
        var small = pick.Icon is not null && !staged;

        var b = new Button { ToggleMode = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = CardSize(small) };
        TouchMode.Fit(b);
        var normal = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0), CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10 };
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(1, 1, 1, TouchMode.On ? 0 : 0.13f);
        var pressed = (StyleBoxFlat)normal.Duplicate();
        pressed.BgColor = new Color(0.3f, 0.6f, 1f, 0.28f);
        pressed.BorderColor = new Color(0.45f, 0.72f, 1f);
        pressed.BorderWidthLeft = pressed.BorderWidthRight = pressed.BorderWidthTop = pressed.BorderWidthBottom = 2;
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", pressed);
        b.AddThemeStyleboxOverride("hover_pressed", pressed);
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        parent.AddChild(b);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        col.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        col.AddThemeConstantOverride("separation", 2);
        b.AddChild(col);
        col.AddChild(new TextureRect
        {
            Texture = picture,
            CustomMinimumSize = PictureSize(small),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        var name = NewLabel(col, 15);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        var money = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        money.AddThemeConstantOverride("separation", 4);
        col.AddChild(money);
        NewIcon(money, "coin", 14, new Color(1f, 0.82f, 0.3f));
        var price = NewLabel(money, 15, new Color(1f, 0.86f, 0.5f));
        money.Modulate = new Color(1, 1, 1, cost >= 0 ? 1 : 0);
        var run = NewLabel(col, 12, new Color(0.72f, 0.76f, 0.82f));
        run.HorizontalAlignment = HorizontalAlignment.Center;
        // on a phone it is told beside the tool in hand
        run.Visible = !TouchMode.On;
        _runTexts[(tool, pick.Variant)] = run;
        if (staged) SignatureCard(col, tool, money);
        Localized(() =>
        {
            name.Text = L10n.T(key);
            b.CustomMinimumSize = b.CustomMinimumSize with { X = Mathf.Max(CardSize(small).X, name.GetCombinedMinimumSize().X + 20) };
            price.Text = cost < 0 ? " " : pick.PerCell ? Fmt(cost) + L10n.T("perCell") : Fmt(cost);
            b.TooltipText = L10n.Tip(key) + (ToolController.Placed(tool) is { } kind && !Specs.IsPark(kind) ? "\n" + L10n.T("needs.street") : "");
        });
        void Run()
        {
            run.Text = Upkeep() is > 0 and var upkeep ? $"−{Fmt(upkeep)}{(pick.PerCell ? L10n.T("perCell") : "")}{L10n.T("perDay")}" : " ";
        }
        Localized(Run);
        _runs.Add(Run);
        return b;
    }

    /// <summary>What the cards in the trays say it costs to run a thing, which goes up with the city.</summary>
    private readonly List<Action> _runs = [];
    private readonly Dictionary<(Tool, bool Variant), Label> _runTexts = [];
    private double _upkeepFactor = 1;

    private void ShowUpkeep(HudData d)
    {
        if (d.UpkeepFactor == _upkeepFactor) return;
        _upkeepFactor = d.UpkeepFactor;
        foreach (var run in _runs) run();
    }

    /// <summary>Centre of a tool's toolbar button (development checks).</summary>
    internal Vector2 ToolPoint(Tool t, bool variant = false) => _toolButtons[(t, variant)].GetGlobalRect().GetCenter();

    internal Vector2 MovePoint => _card.MovePoint;
    internal Vector2 BuildingMapPoint => _card.BuildingMapPoint;
    internal string PoliceTip => _card.PoliceTip;
    internal bool ShopBadgeIsRed => _card.ShopBadgeIsRed;
    internal Vector2 CloseCardPoint => _card.ClosePoint;
    internal Vector2 LeaveMapPoint => _leaveMap!.GetGlobalRect().GetCenter();

    /// <summary>A tray of choices is on screen; one of its cards is picked (development checks).</summary>
    internal bool TrayOpen => _flyouts.Exists(f => f.panel.Visible);
    internal bool CardPicked => _flyouts.Exists(f => f.panel.Visible) && System.Linq.Enumerable.Any(_cards.Values, c => c.IsVisibleInTree() && c.ButtonPressed);
    internal Vector2 CardPoint(Tool t, bool variant = false) => _cards[(t, variant)].GetGlobalRect().GetCenter();

    /// <summary>Press a toolbar button as the mouse would (development checks).</summary>
    internal void PressTool(Tool t, bool variant = false)
    {
        if (!_cards.TryGetValue((t, variant), out var card))
        {
            _toolButtons[(t, variant)].EmitSignal(BaseButton.SignalName.Pressed);
            return;
        }
        if (!card.IsVisibleInTree()) _toolButtons[(t, variant)].EmitSignal(BaseButton.SignalName.Pressed);
        card.ButtonPressed = true;
        card.EmitSignal(BaseButton.SignalName.Pressed);
    }

    public void OnToolChanged(Tool t)
    {
        if (t != Tool.Event) _events.Drop();
        if (TouchMode.On) FollowTool(t);
        if (t != Tool.Inspect || _main.Tools.Choosing) ShutPanels();
        if (!_toolButtons.TryGetValue((t == Tool.Move ? Tool.Inspect : t, _main.Tools.Variant), out var b)) return;
        if (t == Tool.Inspect && _main.Tools.Choosing && _tray is not null) b = _tray;
        _tray = b;
        b.ButtonPressed = true;
        foreach (var other in _cards.Values) other.ButtonPressed = false;
        if (_cards.TryGetValue((t, _main.Tools.Variant), out var card)) card.ButtonPressed = true;
        foreach (var (button, panel) in _flyouts)
            panel.Visible = _main.Tools.Choosing && button == b && !(TouchMode.On && t is not (Tool.Inspect or Tool.Event));
    }

    /// <summary>The panel of the domain map in hand: what it is, its figures, the ways of looking at it, what the colours mean.</summary>
    private void BuildDomain(Control root)
    {
        _domain = NewPanel(root, 0.83f);
        _domain.Visible = false;
        _domainBody = new VBoxContainer { CustomMinimumSize = new Vector2(232, 0) };
        _domainBody.AddThemeConstantOverride("separation", 8);
        _domain.AddChild(_domainBody);
        _main.Domains.Changed += FillDomain;
        _main.Domains.Changed += () =>
        {
            if (_main.Domains.Current == Domain.None) return;
            ShutPanels();
            // a map opened by its figure has no tools to choose from
            if (!_main.Tools.Choosing) _toolsOpen = false;
        };
        Localized(FillDomain);
    }

    private void FillDomain()
    {
        var maps = _main.Domains;
        foreach (var c in _domainBody.GetChildren()) c.QueueFree();
        _domainStats = -1;
        _charts.Clear();
        _light = null;
        _building = null;
        _domain.Visible = maps.Current != Domain.None;
        if (maps.Current == Domain.None) return;

        var (icon, tint) = Domains.Look(maps.Current);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 8);
        _domainBody.AddChild(head);
        NewIcon(head, icon, 24, tint);
        var title = NewLabel(head, 18);
        title.Text = L10n.T("domain." + maps.Current);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var close = NewButton(head, "cross", null, 14);
        close.Pressed += () => _main.Tools.SetTool(Tool.Inspect);
        close.TooltipText = L10n.T("close");
        _leaveMap = close;

        _commutes = null;
        // all but the map of a single building: charts, each the switch for its own map
        if (maps.Current != Domain.Building)
        {
            if (maps.Current == Domain.Money) FillBooks(head);
            else if (maps.Current == Domain.People) FillFolk(head);
            else if (maps.Current == Domain.Mood) FillMood(head);
            else if (maps.Current is Domain.Police or Domain.Fire or Domain.Health) FillCare();
            else FillField();
            if (!maps.ClayOn) _light = Brightness(_domainBody, 18, 120);
            ShowFigures();
            return;
        }

        var views = Domains.Views[maps.Current];
        if (views.Length > 1)
        {
            var group = new ButtonGroup();
            var list = new VBoxContainer();
            list.AddThemeConstantOverride("separation", 3);
            _domainBody.AddChild(list);
            for (var i = 0; i < views.Length; i++)
            {
                var index = i;
                // a building only has the maps that mean something for it
                if (Array.IndexOf(maps.BuildingViews, (TripView)i) < 0) continue;
                var name = views[i].Key;
                if (name == "building.commute" && maps.BuildingIsHome) name = "building.commute.home";
                var b = new Button { Text = L10n.T("view." + name), ToggleMode = true, ButtonGroup = group, ButtonPressed = i == maps.ViewIndex, Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 30) };
                b.AddThemeFontSizeOverride("font_size", 15);
                var on = new StyleBoxFlat { BgColor = new Color(0.3f, 0.6f, 1f, 0.4f), CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7, ContentMarginLeft = 10, ContentMarginRight = 10 };
                var off = (StyleBoxFlat)on.Duplicate();
                off.BgColor = new Color(1, 1, 1, 0.05f);
                var over = (StyleBoxFlat)on.Duplicate();
                over.BgColor = new Color(1, 1, 1, 0.13f);
                b.AddThemeStyleboxOverride("normal", off);
                b.AddThemeStyleboxOverride("hover", over);
                b.AddThemeStyleboxOverride("pressed", on);
                b.AddThemeStyleboxOverride("hover_pressed", on);
                b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
                b.TooltipText = L10n.T("view." + name + ".d");
                if (b.TooltipText.StartsWith("view.")) b.TooltipText = "";
                b.Pressed += () => maps.SetView(index);
                list.AddChild(TouchMode.Fit(b));
            }
        }

        if (maps.ShowsCommutes) _domainBody.AddChild(_commutes = new CommutePanel { Visible = false });
        if (maps.Building is { } its) _domainBody.AddChild(_building = new BuildingMapPanel(its) { Visible = false });
    }

    private HSlider? _light, _nightLight;

    /// <summary>How bright the nights are: the same setting in the plain view's card and in the settings, so each follows the other.</summary>
    private HSlider Brightness(Container parent, int size, int width)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", size > 18 ? 10 : 8);
        parent.AddChild(row);
        var moon = NewIcon(row, "moon", size);
        // the view's card is thrown away and filled again, also for a new language: only what stays may be kept for renaming
        if (parent == _domainBody) (moon.MouseFilter, moon.TooltipText) = (Control.MouseFilterEnum.Stop, L10n.Tip("night.light"));
        else Tip(moon, "night.light");
        var slider = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = Settings.NightLight, CustomMinimumSize = new Vector2(width, 24), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
        row.AddChild(TouchMode.Fit(slider));
        var value = NewLabel(row, size > 18 ? 18 : 15);
        value.CustomMinimumSize = new Vector2(size > 18 ? 52 : 30, 0);
        value.Text = $"{Settings.NightLight * 100:0}";
        slider.ValueChanged += v =>
        {
            value.Text = $"{v * 100:0}";
            if (Mathf.IsEqualApprox((float)v, Settings.NightLight)) return;
            Settings.SetNightLight((float)v);
            foreach (var other in new[] { _light, _nightLight })
                if (other is not null && other != slider && IsInstanceValid(other)) other.Value = v;
        };
        return slider;
    }

    private CommutePanel? _commutes;
    private BuildingMapPanel? _building;

    private void RefreshDomain()
    {
        var maps = _main.Domains;
        // a day picked here shows at once
        _building?.Refresh();
        if (maps.Current == Domain.None || maps.StatsVersion == _domainStats) return;
        _domainStats = maps.StatsVersion;
        if (maps.Current != Domain.Building)
        {
            ShowFigures();
            return;
        }
        if (_commutes is null || maps.Commute is not { } watch) return;
        _commutes.Visible = watch.Centre >= 0;
        if (_commutes.Visible) _commutes.Show(watch);
    }

    private CheckBox _autoLink = null!;

    /// <summary>What a click with a station or a stop does goes by the setting, so the cards say so too.</summary>
    private void LinkTips()
    {
        _cards[(Tool.Station, false)].TooltipText = Settings.AutoLink ? $"{L10n.T("MetroStation")}\n{L10n.T("MetroStation.link")}" : L10n.Tip("MetroStation");
        _cards[(Tool.BusStop, false)].TooltipText = Settings.AutoLink ? $"{L10n.T("BusStop")}\n{L10n.T("BusStop.link")}" : L10n.Tip("BusStop");
    }

    private void BuildSettings(Control root)
    {
        _settings = NewPanel(root, 0.83f);
        _settings.Visible = false;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        _settings.AddChild(col);
        if (TouchMode.On) SettingsButtons(col);

        var pan = new HBoxContainer();
        pan.AddThemeConstantOverride("separation", 10);
        col.AddChild(pan);
        Tip(NewIcon(pan, "pan", 22), "pan");
        var s = new HSlider { MinValue = Settings.PanMin, MaxValue = Settings.PanMax, Step = 0.05, Value = Settings.PanSensitivity, CustomMinimumSize = new Vector2(220, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
        pan.AddChild(TouchMode.Fit(s));
        var v = NewLabel(pan, 18);
        v.CustomMinimumSize = new Vector2(52, 0);
        v.Text = $"{Settings.PanSensitivity:0.00}×";
        s.ValueChanged += val =>
        {
            Settings.SetPan((float)val);
            v.Text = $"{Settings.PanSensitivity:0.00}×";
        };

        var snd = new HBoxContainer();
        snd.AddThemeConstantOverride("separation", 10);
        col.AddChild(snd);
        Tip(NewIcon(snd, "sound", 22), "sound");
        var vs = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = Settings.Volume, CustomMinimumSize = new Vector2(220, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
        snd.AddChild(TouchMode.Fit(vs));
        var vv = NewLabel(snd, 18);
        vv.CustomMinimumSize = new Vector2(52, 0);
        vv.Text = $"{Settings.Volume * 100:0}";
        vs.ValueChanged += val =>
        {
            Settings.SetVolume((float)val);
            vv.Text = $"{Settings.Volume * 100:0}";
        };

        _nightLight = Brightness(col, 22, 220);

        var jump = new CheckBox { ButtonPressed = Settings.TimeJump, FocusMode = Control.FocusModeEnum.None };
        jump.AddThemeFontSizeOverride("font_size", 16);
        jump.AddThemeConstantOverride("h_separation", 10);
        jump.AddThemeIconOverride("checked", Icons.Texture("tickOn", 22, new Color(0.45f, 0.75f, 1f)));
        jump.AddThemeIconOverride("unchecked", Icons.Texture("tickOff", 22));
        col.AddChild(TouchMode.Fit(jump));
        Localized(() => (jump.Text, jump.TooltipText) = (L10n.T("jump.allow"), L10n.T("jump.allow.d")));
        jump.Toggled += on =>
        {
            Settings.SetTimeJump(on);
            if (!on) _jump.Visible = false;
        };
        _allowJump = jump;

        var signals = new CheckBox { ButtonPressed = Settings.Signals, FocusMode = Control.FocusModeEnum.None };
        signals.AddThemeFontSizeOverride("font_size", 16);
        signals.AddThemeConstantOverride("h_separation", 10);
        signals.AddThemeIconOverride("checked", Icons.Texture("tickOn", 22, new Color(0.45f, 0.75f, 1f)));
        signals.AddThemeIconOverride("unchecked", Icons.Texture("tickOff", 22));
        col.AddChild(TouchMode.Fit(signals));
        Localized(() => (signals.Text, signals.TooltipText) = (L10n.T("signals.on"), L10n.T("signals.on.d")));
        signals.Toggled += Settings.SetSignals;

        var link = _autoLink = new CheckBox { ButtonPressed = Settings.AutoLink, FocusMode = Control.FocusModeEnum.None };
        link.AddThemeFontSizeOverride("font_size", 16);
        link.AddThemeConstantOverride("h_separation", 10);
        link.AddThemeIconOverride("checked", Icons.Texture("tickOn", 22, new Color(0.45f, 0.75f, 1f)));
        link.AddThemeIconOverride("unchecked", Icons.Texture("tickOff", 22));
        col.AddChild(TouchMode.Fit(link));
        Localized(() => (link.Text, link.TooltipText) = (L10n.T("link.auto"), L10n.T("link.auto.d")));
        link.Toggled += on =>
        {
            Settings.SetAutoLink(on);
            LinkTips();
        };

        var fps = new CheckBox { ButtonPressed = Settings.ShowFps, FocusMode = Control.FocusModeEnum.None };
        fps.AddThemeFontSizeOverride("font_size", 16);
        fps.AddThemeConstantOverride("h_separation", 10);
        fps.AddThemeIconOverride("checked", Icons.Texture("tickOn", 22, new Color(0.45f, 0.75f, 1f)));
        fps.AddThemeIconOverride("unchecked", Icons.Texture("tickOff", 22));
        col.AddChild(TouchMode.Fit(fps));
        Localized(() => fps.Text = L10n.T("fps.on"));
        fps.Toggled += on =>
        {
            Settings.SetShowFps(on);
            _fps.Visible = on && !Choosing;
        };

        var lang = new HBoxContainer();
        lang.AddThemeConstantOverride("separation", 10);
        col.AddChild(lang);
        Tip(NewIcon(lang, "globe", 22), "language");
        var tongues = new ButtonGroup();
        foreach (var (id, label) in new[] { (0, "繁體中文"), (1, "English") })
        {
            var b = new Button { Text = label, ToggleMode = true, ButtonGroup = tongues, ButtonPressed = Settings.Language == id, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(104, 32) };
            b.AddThemeFontSizeOverride("font_size", 15);
            b.Pressed += () => Settings.SetLanguage(id);
            lang.AddChild(TouchMode.Fit(b));
        }

        // a phone has one quality, so there is nothing to choose
        if (TouchMode.On) return;
        var q = new HBoxContainer();
        q.AddThemeConstantOverride("separation", 10);
        col.AddChild(q);
        col.MoveChild(q, lang.GetIndex());
        Tip(NewIcon(q, "quality", 22), "quality");
        var group = new ButtonGroup();
        for (var i = 0; i < 3; i++)
        {
            var b = new Button { ToggleMode = true, ButtonGroup = group, CustomMinimumSize = new Vector2(52, 32), FocusMode = Control.FocusModeEnum.None, Flat = true };
            var bars = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            bars.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            bars.AddThemeConstantOverride("separation", 3);
            for (var k = 0; k < 3; k++)
                bars.AddChild(new ColorRect { CustomMinimumSize = new Vector2(6, 6 + k * 4), SizeFlagsVertical = Control.SizeFlags.ShrinkEnd, Color = k <= i ? Colors.White : new Color(1, 1, 1, 0.18f), MouseFilter = Control.MouseFilterEnum.Ignore });
            b.AddChild(bars);
            var level = i;
            b.Toggled += on => b.Modulate = new Color(1, 1, 1, on ? 1 : 0.35f);
            b.ButtonPressed = Settings.Quality == i;
            b.Modulate = new Color(1, 1, 1, b.ButtonPressed ? 1 : 0.35f);
            b.Pressed += () => PickQuality(level);
            _qualityButtons[i] = b;
            q.AddChild(b);
        }
    }

    private readonly Button[] _qualityButtons = new Button[3];

    /// <summary>
    /// Heavy graphics are asked about twice: before switching, and again once the player has seen how the game runs with them.
    /// Without that second yes within five seconds the old setting comes back.
    /// </summary>
    internal void PickQuality(int level)
    {
        var before = Settings.Quality;
        void Sync() => _qualityButtons[Settings.Quality].ButtonPressed = true;
        if (level < 2 || level <= before)
        {
            Settings.SetQuality(level);
            return;
        }
        Sync();
        Ask("ask.quality", "", () =>
        {
            Settings.SetQuality(level);
            Sync();
            Ask("ask.keep", "", () => { }, () => { Settings.SetQuality(before); Sync(); }, 5);
        });
    }

    private PanelContainer _ask = null!;
    private Label _askTitle = null!, _askDetail = null!, _askLeft = null!;
    private Action? _askYes, _askNo;
    private double _askTime;
    private Button _askYesButton = null!, _askNoButton = null!;

    public Vector2 AskYesPoint() => _askYesButton.GetGlobalRect().GetCenter();

    private void BuildAsk(Control root)
    {
        _ask = NewPanel(root, 0.96f);
        _ask.Visible = false;
        var col = new VBoxContainer { CustomMinimumSize = new Vector2(300, 0) };
        col.AddThemeConstantOverride("separation", 12);
        _ask.AddChild(col);
        _askTitle = NewLabel(col, 18);
        _askTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _askDetail = NewLabel(col, 15, new Color(0.8f, 0.85f, 0.92f));
        _askDetail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 10);
        col.AddChild(row);
        _askLeft = NewLabel(row, 16, new Color(1f, 0.8f, 0.4f));
        _askLeft.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _askNoButton = AskButton(row, "ask.no", new Color(1, 1, 1, 0.12f));
        _askNoButton.Pressed += () => Answer(false);
        _askYesButton = AskButton(row, "ask.yes", new Color(0.25f, 0.5f, 0.95f));
        _askYesButton.Pressed += () => Answer(true);
    }

    private Button AskButton(Control row, string key, Color bg)
    {
        var b = new Button { FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(96, 36) };
        b.AddThemeFontSizeOverride("font_size", 16);
        var box = new StyleBoxFlat { BgColor = bg, CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 };
        var over = (StyleBoxFlat)box.Duplicate();
        over.BgColor = bg.Lightened(0.15f);
        b.AddThemeStyleboxOverride("normal", box);
        b.AddThemeStyleboxOverride("disabled", box);
        b.AddThemeStyleboxOverride("hover", over);
        b.AddThemeStyleboxOverride("pressed", over);
        Localized(() => b.Text = L10n.T(key));
        row.AddChild(TouchMode.Fit(b));
        return b;
    }

    /// <summary>Asks the player to confirm. With <paramref name="seconds"/> the question answers itself "no" when time runs out.</summary>
    /// <param name="yesKey">What the two buttons say.</param>
    public void Ask(string titleKey, string detail, Action yes, Action? no = null, double seconds = 0, string yesKey = "ask.yes", string noKey = "ask.no")
    {
        if (_ask.Visible) Answer(false);
        AnswerPay(false);
        _askTitle.Text = L10n.T(titleKey);
        _askDetail.Text = detail != "" ? detail : L10n.T(titleKey + ".d");
        (_askYes, _askNo, _askTime) = (yes, no, seconds);
        _askLeft.Text = "";
        (_askYesButton.Text, _askNoButton.Text) = ($" {L10n.T(yesKey)} ", $" {L10n.T(noKey)} ");
        _ask.Visible = true;
    }

    public bool Asking => _ask.Visible || _pay.Visible;

    internal void Answer(bool yes)
    {
        _ask.Visible = false;
        var (y, n) = (_askYes, _askNo);
        _askYes = _askNo = null;
        (yes ? y : n)?.Invoke();
    }

    private void BuildInspector(Control root)
    {
        _leader = new Leader { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _leader.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_leader);
        _card = new StatusCard { Visible = false };
        root.AddChild(_card);
        _card.OpenMap += d => _main.Domains.Set(d);
        _card.OpenBuildingMap += _main.ShowBuildingMap;
        _card.Close += _main.ClearSelection;
        _card.SetCoaches += (id, count) => _main.Host.Enqueue(new SetCoaches(id, count));
        _card.SetRushCoaches += (id, count) => _main.Host.Enqueue(new SetRushCoaches(id, count));
        _card.Move += id => _main.Tools.StartMove(id);
    }

    internal static ProgressBar NewBar(Control parent, float width)
    {
        var bar = new ProgressBar { MinValue = 0, MaxValue = 1, ShowPercentage = false, CustomMinimumSize = new Vector2(width, 10), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Palette.Good, CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 });
        bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.12f), CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 });
        parent.AddChild(bar);
        return bar;
    }

    private void BuildLine(Control root)
    {
        _line = NewPanel(root, 0.83f);
        _line.Visible = false;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        _line.AddChild(col);

        HBoxContainer Row(Control? parent = null)
        {
            var r = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Stop };
            r.AddThemeConstantOverride("separation", 10);
            (parent ?? col).AddChild(r);
            return r;
        }
        static void Spacer(Control r) => r.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        // the name on the left, what is measured at the right edge, and an explanation over the whole row
        HBoxContainer Named(string key, Control? parent = null)
        {
            var r = Row(parent);
            var name = NewLabel(r, 16, new Color(0.72f, 0.76f, 0.82f));
            Localized(() => name.Text = L10n.T(key));
            Tip(r, key);
            return r;
        }

        var head = Row();
        _lineSwatch = new ColorRect { CustomMinimumSize = new Vector2(22, 22), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        head.AddChild(_lineSwatch);
        _lineKind = NewIcon(head, "bus", 22, Palette.Bus);
        _lineTitle = NewLabel(head, 18);
        _lineBroken = NewIcon(head, "broken", 22, Palette.Bad);
        Tip(_lineBroken, "line.broken");
        Spacer(head);
        _lineDelete = NewButton(head, "garbage", new Color(1f, 0.55f, 0.45f), px: 18);
        Tip(_lineDelete, "line.delete");
        _lineDelete.Pressed += () => _main.DeleteLine(_lineId, _lineMetro);

        var waiting = Named("stopBars");
        Spacer(waiting);
        _lineWaiting = NewLabel(waiting, 18);
        _lineStops = new StopBars { CustomMinimumSize = new Vector2(0, 44) };
        col.AddChild(_lineStops);
        Tip(_lineStops, "stopBars");

        (HBoxContainer, Label, HSlider, Label) Fleet()
        {
            var r = Row();
            var name = NewLabel(r, 16, new Color(0.72f, 0.76f, 0.82f));
            var slider = new HSlider { MinValue = BusNetwork.MinBuses, MaxValue = BusNetwork.MaxBuses, Step = 1, CustomMinimumSize = new Vector2(190, 24), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
            r.AddChild(TouchMode.Fit(slider));
            return (r, name, slider, NewLabel(r, 18));
        }
        (_lineFleetRow, _lineFleet, _lineBuses, _lineBusCount) = Fleet();
        (_lineRushRow, _lineRushName, _lineRush, _lineRushCount) = Fleet();
        _lineBusCount.HorizontalAlignment = _lineRushCount.HorizontalAlignment = HorizontalAlignment.Right;
        _lineRush.ValueChanged += val =>
        {
            if (!_syncingSliders && _lineId >= 0) _main.Host.Enqueue(new SetLineRushBuses(_lineId, (int)val));
        };
        _lineBuses.ValueChanged += val =>
        {
            if (_syncingSliders || _lineId < 0) return;
            if (!_lineMetro) _main.Host.Enqueue(new SetLineBuses(_lineId, (int)val));
            else if (!_draggingTrains) SetTrains((int)val);
        };
        _lineBuses.DragStarted += () => _draggingTrains = _lineMetro;
        _lineBuses.DragEnded += _ =>
        {
            if (!_draggingTrains) return;
            _draggingTrains = false;
            if (_lineId >= 0) SetTrains((int)_lineBuses.Value);
        };

        var riders = Named("line.riders");
        Spacer(riders);
        _lineRiders = NewLabel(riders, 18);

        var load = Named("line.load");
        _lineLoadRow = load;
        Spacer(load);
        _lineLoad = NewBar(load, 110);
        _lineLoadPct = NewLabel(load, 18);

        var headway = Named("line.headway");
        Spacer(headway);
        _lineHeadway = NewLabel(headway, 18);

        var upkeep = Named("line.upkeep");
        _lineUpkeepRow = upkeep;
        Spacer(upkeep);
        _lineUpkeep = NewLabel(upkeep, 18, Palette.Bad);

        _lineBooks = new VBoxContainer();
        _lineBooks.AddThemeConstantOverride("separation", 6);
        col.AddChild(_lineBooks);
        var income = Named("line.income", _lineBooks);
        Spacer(income);
        _lineIncome = NewLabel(income, 18, Palette.Good);
        var cost = Named("line.cost", _lineBooks);
        Spacer(cost);
        _lineCost = NewLabel(cost, 18, Palette.Bad);
        var net = Named("line.net", _lineBooks);
        Spacer(net);
        _lineNet = NewLabel(net, 18);
        var even = Named("line.even", _lineBooks);
        Spacer(even);
        _lineEven = NewBar(even, 80);
        _lineEvenText = NewLabel(even, 18);
    }

    /// <summary>Writes what a line of buses calls otherwise than one of trains.</summary>
    private void NameLine(bool metro)
    {
        if (_lineSaid == (metro, Settings.Language)) return;
        _lineSaid = (metro, Settings.Language);
        var kind = metro ? "metro" : "bus";
        _lineTitle.Text = L10n.T($"line.title.{kind}");
        _lineFleet.Text = L10n.T($"line.fleet.{kind}");
        _lineFleetRow.TooltipText = L10n.Tip($"line.fleet.{kind}");
        _lineRushName.Text = L10n.T("line.rush");
        _lineRushRow.TooltipText = L10n.Tip("line.rush");
        _lineRushRow.Visible = !metro;
        // the two sliders of a bus line begin and end at the same place
        foreach (var name in new[] { _lineFleet, _lineRushName }) name.CustomMinimumSize = new Vector2(metro ? 0 : 84, 0);
        foreach (var count in new[] { _lineBusCount, _lineRushCount }) count.CustomMinimumSize = new Vector2(metro ? 0 : 48, 0);
        _lineLoadRow.TooltipText = $"{L10n.T("line.load")}\n{string.Format(L10n.T("line.load.d"), metro ? MetroNetwork.TrainCapacity : BusNetwork.Capacity)}";
        _lineUpkeepRow.TooltipText = L10n.Tip($"line.upkeep.{kind}");
    }

    private void SetTrains(int count)
    {
        var (id, more) = (_lineId, count - _lineTrains);
        if (more > 0)
            AskPay(new MetroQuote("pay.trains", (long)more * MetroNetwork.TrainCost, (long)more * MetroNetwork.TrainUpkeep), bond => _main.Host.Enqueue(new SetMetroTrains(id, count, bond)));
        else if (more < 0)
            AskPay(new MetroQuote("pay.sellTrains", (long)more * MetroNetwork.TrainResale, (long)more * MetroNetwork.TrainUpkeep, Detail: string.Format(L10n.T("pay.trainsTo"), _lineTrains, count)), _ => _main.Host.Enqueue(new SetMetroTrains(id, count)));
    }

    private void BuildBankrupt(Control root)
    {
        _bankrupt = NewPanel(root, 0.95f);
        _bankrupt.Visible = false;
        var col = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        col.AddThemeConstantOverride("separation", 16);
        _bankrupt.AddChild(col);
        var icon = NewIcon(col, "broken", 96, Palette.Bad);
        icon.CustomMinimumSize = new Vector2(220, 110);
        var again = NewButton(col, "restart", px: 40);
        again.Pressed += () => _main.NewCity(false);
        Tip(again, "restart");
    }

    /// <summary>Moves the open metro line's train slider, as the player would (for the automated tour).</summary>
    internal void AskTrains(int count) => _lineBuses.Value = count;

    public void ShowSettings() => Open(_settings);

    public void HideSettings() => Shut(_settings);

    /// <summary>Drags one of the two brightness sliders, for screenshots.</summary>
    public void SlideBrightness(bool inView, float to) => (inView ? _light : _nightLight)!.Value = to;

    /// <summary>Centre of the line panel's delete button (for the automated playtest).</summary>
    public Vector2 LineDeletePoint() => _lineDelete.GetGlobalRect().GetCenter();

    /// <summary>Screen point at a fraction along the bus-count slider (for the automated playtest).</summary>
    public Vector2 LineSliderPoint(float t)
    {
        var r = _lineBuses.GetGlobalRect();
        return new Vector2(r.Position.X + r.Size.X * t, r.Position.Y + r.Size.Y / 2);
    }


    // ---------- per-frame ----------
    public void Refresh(HudData d, double delta)
    {
        ShowEvents(d);
        RefreshAdviser(d);
        if (_fps.Visible) _fps.Text = $"{Engine.GetFramesPerSecond():0} fps";
        Layout();
        foreach (var light in _lights.Values) light.Refresh();
        _money.Text = Fmt(d.Money);
        ShowUpkeep(d);
        var net = d.Income - d.Expense;
        _delta.Text = d.History.Count > 0 ? Fmt(Math.Abs(net)) : "";
        _deltaArrow.Visible = d.History.Count > 0;
        _deltaArrow.Texture = Icons.Texture(net >= 0 ? "arrowUp" : "arrowDown", 28, net >= 0 ? Palette.Good : Palette.Bad);
        _delta.AddThemeColorOverride("font_color", net >= 0 ? Palette.Good : Palette.Bad);
        _pop.Text = Fmt(d.Population);
        _jobs.Text = Fmt(d.Jobs);
        RefreshMood(d);
        UpdateDemand(d);
        RefreshCalls(d);
        var h = (int)d.Hour;
        var m = (int)((d.Hour - h) * 60);
        if (TouchMode.On) (_clock.Text, _date.Text) = ($"{h:00}:{m:00}", $"{L10n.Date(d.Day)} {L10n.Weekday(d.Day)}");
        else _clock.Text = $"{L10n.Date(d.Day)} {L10n.Weekday(d.Day)}  {h:00}:{m:00}";
        var night = d.Hour < 6 || d.Hour >= 18;
        _dayIcon.Texture = Icons.Texture(night ? "moon" : "sun", 40, night ? new Color(0.75f, 0.82f, 1f) : new Color(1f, 0.85f, 0.4f));
        RefreshDomain();
        RefreshJump(d);
        if (_ask.Visible && _askTime > 0)
        {
            _askTime -= delta;
            _askLeft.Text = Mathf.CeilToInt(Math.Max(_askTime, 0)).ToString();
            if (_askTime <= 0) Answer(false);
        }

        _undo.Disabled = !(d.CanUndo && !d.Bankrupt || _main.Tools.MidStep);
        if (TouchMode.On) _undo.Visible = !_undo.Disabled && !_start.Visible;
        if (_pay.Visible) RefreshPay();
        RefreshWarning(d.NegativeDays, d.Bankrupt, delta);
        RefreshMilestone(d, delta);
        RefreshSignature(d);

        foreach (var e in d.Events)
            if (e == SimEvent.NotEnoughMoney) _flash = 1;
        _flash = Mathf.Max(0, _flash - (float)delta * 1.5f);
        _money.AddThemeColorOverride("font_color", Colors.White.Lerp(Palette.Bad, _flash));

        if (_main.Domains.Current == Domain.Money)
        {
            ShowGoals(d);
            _graph.Set(d.History, d.Money);
            _eventRow.Visible = d.EventTakings > 0;
            _eventTakings.Text = Fmt(d.EventTakings);
            _bonds.Visible = d.BondOwed > 0;
            _bondDaily.Text = $"−{Fmt(d.BondDaily)}{L10n.T("perDay")}";
            _bondLeft.Text = $"{string.Format(L10n.T("bond.days"), d.BondDays)}   ${d.BondOwed:#,0}";
            _broke.Visible = d.NegativeDays > 0;
            _brokeDays.Text = $"{d.NegativeDays} / {Specs.BankruptDays}";
            _loans.Visible = d.Loans > 0;
            for (var i = 0; i < _loanPips.GetChildCount(); i++)
                ((ColorRect)_loanPips.GetChild(i)).Color = i < d.Loans ? new Color(1f, 0.75f, 0.3f) : new Color(1, 1, 1, 0.15f);
        }

        if (d.Bankrupt && !_bankrupt.Visible) DropQuestions();
        _bankrupt.Visible = d.Bankrupt;

        _card.Visible = _leader.Visible = d.Selected is not null;
        if (d.Selected is { } s)
        {
            _card.Show(s);
            _selected = s;
        }

        if (d.Line is { } line)
        {
            _line.Visible = true;
            _domain.Visible = false;
            _lineId = line.Id;
            if (_lineMetro != line.Metro || _lineKind.Texture is null)
            {
                _lineMetro = line.Metro;
                _lineKind.Texture = Icons.Texture(line.Metro ? "metro" : "bus", 44, line.Metro ? new Color(0.45f, 0.75f, 1f) : Palette.Bus);
            }
            NameLine(line.Metro);
            _syncingSliders = true;
            _lineBuses.MaxValue = line.Metro ? MetroNetwork.MaxTrains : BusNetwork.MaxBuses;
            // trains cost money and only half comes back: no stray wheel ticks, and no moving the number that is being asked about
            _lineBuses.Scrollable = !line.Metro;
            _lineBuses.Editable = !_pay.Visible;
            _syncingSliders = false;
            _lineSwatch.Color = line.Metro ? Palette.MetroLine(line.Color) : Palette.BusLine(line.Color);
            _lineBroken.Visible = line.Broken;
            _lineWaiting.Text = string.Format(L10n.T("line.people"), Fmt(line.Waiting));
            _lineStops.Set(line.Stops, line.Metro ? MetroNetwork.TrainCapacity : BusNetwork.Capacity, _lineSwatch.Color);
            _syncingSliders = true;
            // a number the player is still choosing, or being asked about, stays put
            if (!_draggingTrains && !_pay.Visible && (int)_lineBuses.Value != line.Buses) _lineBuses.Value = line.Buses;
            if (!line.Metro && (int)_lineRush.Value != line.RushBuses) _lineRush.Value = line.RushBuses;
            _syncingSliders = false;
            _lineRushCount.Text = string.Format(L10n.T("line.count.bus"), (int)_lineRush.Value);
            _lineTrains = line.Buses;
            _lineBusCount.Text = string.Format(L10n.T(line.Metro ? "line.count.metro" : "line.count.bus"), (int)_lineBuses.Value);
            _lineRiders.Text = string.Format(L10n.T("line.people"), Fmt(line.Riders));
            _lineLoad.Value = line.AvgLoad;
            ((StyleBoxFlat)_lineLoad.GetThemeStylebox("fill")).BgColor = line.PeakLoad > 0.95f ? Palette.Bad : line.PeakLoad > 0.75f ? Palette.Power : Palette.Good;
            _lineLoadPct.Text = $"{line.AvgLoad * 100:0}%";
            static string Minutes(float m) => m.ToString(m < 10 ? "0.0" : "0");
            _lineHeadway.Text = line.Metro || line.RushBuses == line.Buses ? string.Format(L10n.T("line.minutes"), Minutes(line.HeadwayMinutes))
                : string.Format(L10n.T("line.minutes.rush"), Minutes(line.HeadwayMinutes), Minutes(line.RushHeadway));
            _lineUpkeep.Text = "−" + Fmt(line.Upkeep) + L10n.T("perDay");
            _lineBooks.Visible = line.Metro && line.Cost > 0;
            // the books below tell the whole cost, so the trains' share alone would only confuse
            _lineUpkeepRow.Visible = !_lineBooks.Visible;
            var earned = line.Income - line.Cost;
            _lineIncome.Text = Fmt(line.Income);
            _lineCost.Text = Fmt(line.Cost);
            _lineNet.Text = (earned >= 0 ? "+" : "−") + Fmt(Math.Abs(earned));
            _lineNet.AddThemeColorOverride("font_color", earned >= 0 ? Palette.Good : Palette.Bad);
            _lineEven.Value = line.BreakEven > 0 ? Math.Min(1, line.PaidRiders / (float)line.BreakEven) : 0;
            ((StyleBoxFlat)_lineEven.GetThemeStylebox("fill")).BgColor = earned >= 0 ? Palette.Good : Palette.Bad;
            _lineEvenText.Text = $"{line.PaidRiders:#,0} / {line.BreakEven:#,0}";
        }
        else
        {
            _line.Visible = false;
            _domain.Visible = _main.Domains.Current != Domain.None;
            _lineId = -1;
            _draggingTrains = false;
        }

        _metroLink.Refresh();
        _busLink.Refresh();

        var tools = _main.Tools;
        _cost.RemoveThemeStyleboxOverride("normal");
        var onMap = TouchMode.On || GetViewport().GuiGetHoveredControl() is null;
        if (tools.PreviewWhy != Obstacle.None && tools.Hover is not null && onMap)
        {
            _cost.Visible = true;
            _cost.Text = L10n.T(tools.PreviewWhy is (Obstacle.Junction or Obstacle.NoRoad or Obstacle.NoDeck) && tools.Tool == Tool.Ramp ? $"why.{tools.PreviewWhy}.ramp"
                : tools.PreviewWhy == Obstacle.OneWay && tools.Tool == Tool.Ramp ? "why.OneWay.ramp"
                : tools.PreviewAloft && tools.PreviewWhy is (Obstacle.NoThrough or Obstacle.OneWay) ? $"why.{tools.PreviewWhy}.elevated"
                : tools.Tool is Tool.Trumpet or Tool.Cloverleaf && tools.PreviewWhy == Obstacle.NoLights ? "why.NoLights.elevated"
                : ToolController.Shape(tools.Tool) is not null && tools.PreviewWhy is (Obstacle.OneWay or Obstacle.BusStop or Obstacle.Highway) ? $"why.{tools.PreviewWhy}.interchange"
                : ToolController.Circle(tools.Tool) is not null && tools.PreviewWhy == Obstacle.NoLights ? "why.NoLights.roundabout"
                : tools.Tool == Tool.Arterial && tools.PreviewWhy == Obstacle.NoLights ? "why.NoLights.arterial"
                : tools.Tool == Tool.Walkway && tools.PreviewWhy == Obstacle.NeedsCars ? "why.NeedsCars.walkway"
                : ToolController.Placed(tools.Tool) is { } mark && Specs.IsSignature(mark) && tools.PreviewWhy == Obstacle.Road ? "why.Road.signature"
                : tools.Tool == Tool.OwnHighway && tools.PreviewWhy is (Obstacle.Highway or Obstacle.BusStop or Obstacle.Walkway) ? $"why.{tools.PreviewWhy}.own"
                : "why." + tools.PreviewWhy);
            if (tools.PreviewInWay is { } inWay) _cost.Text = string.Format(L10n.T("why.Building.named"), L10n.T(inWay));
            _cost.AddThemeColorOverride("font_color", Colors.White);
            // a sentence needs a ground of its own to be read over the city
            _cost.AddThemeStyleboxOverride("normal", _whyBack);
            _cost.ResetSize();
            _cost.Position = (tools.Pointer + new Vector2(18, 12)).Min(GetViewport().GetVisibleRect().Size - _cost.Size);
        }
        // a bill on screen already says the price
        else if ((tools.PreviewCost > 0 || tools.PreviewLifted is not null || tools.PreviewMinutes is not null || tools.PreviewMalls is not null || tools.PreviewParks is not null || tools.PreviewFlights is not null || tools.PreviewGone.Count > 0 || tools.PreviewSkipsVerge || tools.PreviewOnFoot > 0) && tools.Hover is not null && !Asking && onMap)
        {
            _cost.Visible = true;
            _cost.Text = tools.PreviewCost > 0 ? "-" + Fmt(tools.PreviewCost) : "";
            if (tools.PreviewJunctions > 0) _cost.Text = string.Format(L10n.T(tools.PreviewJunctions == 1 ? "arterial.junction" : "arterial.junctions"), tools.PreviewJunctions) + "\n" + _cost.Text;
            _cost.AddThemeColorOverride("font_color", tools.PreviewAffordable ? Colors.White : Palette.Bad);
            if (tools.PreviewDaily > 0) _cost.Text += $"\n−{Fmt(tools.PreviewDaily)}{L10n.T("perDay")}";
            if (tools.PreviewLoose)
            {
                _cost.Text += "\n" + L10n.T("highway.loose");
                _cost.AddThemeStyleboxOverride("normal", _whyBack);
            }
            if (SignatureWord(tools) is { } worth)
            {
                _cost.Text = worth + (_cost.Text == "" ? "" : "\n") + _cost.Text;
                _cost.AddThemeStyleboxOverride("normal", _whyBack);
            }
            if (tools.PreviewGone.Count > 0)
            {
                _cost.Text += (_cost.Text == "" ? "" : "\n") + Replaces(tools.PreviewGone);
                _cost.AddThemeStyleboxOverride("normal", _whyBack);
            }
            if (tools.PreviewOnFoot > 0)
            {
                _cost.Text += (_cost.Text == "" ? "" : "\n") + string.Format(L10n.T("walkway.onFoot"), tools.PreviewOnFoot);
                if (tools.PreviewUnserved > 0) _cost.Text += "\n" + string.Format(L10n.T("walkway.unserved"), tools.PreviewUnserved);
                _cost.AddThemeStyleboxOverride("normal", _whyBack);
            }
            if (tools.PreviewSkipsVerge)
            {
                _cost.Text += (_cost.Text == "" ? "" : "\n") + L10n.T("why.BesideHighway");
                _cost.AddThemeStyleboxOverride("normal", _whyBack);
            }
            _cost.ResetSize();
            _cost.Position = (tools.Pointer + new Vector2(18, 12)).Min(GetViewport().GetVisibleRect().Size - _cost.Size);
        }
        else if (_main.Domains.PointedBlock is var block and not IndustryBlock.None && onMap)
        {
            _cost.Visible = true;
            _cost.Text = L10n.T("block." + block);
            _cost.AddThemeColorOverride("font_color", Palette.Bad.Lightened(0.3f));
            _cost.Position = tools.Pointer + new Vector2(18, 12);
        }
        else _cost.Visible = false;
        if (TouchMode.On) RefreshTouch();
    }

    /// <summary>Where a panel goes along one axis. One too big for the room keeps its near end, where its name and close button are, in sight.</summary>
    private static float Within(float at, float low, float high) => Mathf.Max(low, Mathf.Min(at, high));

    private void Layout()
    {
        if (TouchMode.On)
        {
            LayoutTouch();
            return;
        }
        var vp = GetViewport().GetVisibleRect().Size;
        var free = TouchMode.Safe(GetWindow(), vp);
        float l = free.Position.X, t = free.Position.Y, r = free.End.X, b = free.End.Y;
        var center = free.GetCenter();
        foreach (var p in new[] { _stats, _time, _topRight, _eventsSoon, _toolbar }) p.Size = Vector2.Zero;
        _stats.Position = new Vector2(l, t);
        _time.Position = new Vector2(l, t + _stats.Size.Y + 8);
        _topRight.Position = new Vector2(r - _topRight.Size.X, t);
        _eventsSoon.Position = new Vector2(r - _eventsSoon.Size.X, t + _topRight.Size.Y + 8);
        _toolbar.Position = new Vector2(center.X - _toolbar.Size.X / 2, b - _toolbar.Size.Y);
        var under = _time.Position.Y + _time.Size.Y + 8;
        var beside = Mathf.Max(_doors["open.demand"].GlobalPosition.X, _time.Position.X + _time.Size.X + 8);
        foreach (var p in new[] { _jump, _wants, _settings, _line, _bankrupt, _card, _domain, _ask, _pay, _warn }) p.Size = Vector2.Zero;
        _settings.Position = new Vector2(r - _settings.Size.X, t + _topRight.Size.Y + 8);
        _jump.Position = new Vector2(_time.Position.X + _time.Size.X + 8, _time.Position.Y);
        _wants.Position = new Vector2(beside, t + _stats.Size.Y + 8);
        _domain.Position = new Vector2(l, under);
        // bottom-left panels sit above the toolbar when the window is too narrow for both
        float Bottom(Control panel) => l + panel.Size.X + 8 > _toolbar.Position.X ? _toolbar.Position.Y - 8 : b;
        // every tray opens in the same place, at the left edge, whichever button it belongs to
        var above = vp.Y;
        foreach (var (_, panel) in _flyouts)
        {
            if (!panel.Visible) continue;
            panel.Size = Vector2.Zero;
            panel.Position = new Vector2(l, _toolbar.Position.Y - panel.Size.Y - 8);
            above = panel.Position.Y - 8;
        }
        PlaceAdviser(l, r);
        if (_adviser.Visible) above = Mathf.Min(above, _adviser.Position.Y - 8);
        if (_domain.Visible)
        {
            var high = Mathf.Min(Bottom(_domain), above) - _domain.Position.Y;
            MapChart.Fit([.. _charts.Values], WholeHeight(_domain), high);
            _domain.Size = Vector2.Zero;
        }
        if (_card.Visible && _selected is { } sel)
        {
            // the card floats beside the building it describes, joined to it by a line
            var world = _main.TopOf(sel);
            var cam = _main.Rig.Camera;
            var at = cam.IsPositionBehind(world) ? new Vector2(vp.X / 2, vp.Y / 2) : cam.UnprojectPosition(world);
            var right = at.X + 70 + _card.Size.X < r;
            var pos = new Vector2(right ? at.X + 70 : at.X - 70 - _card.Size.X, at.Y - _card.Size.Y - 40);
            pos.X = Within(pos.X, l, r - _card.Size.X);
            pos.Y = Within(pos.Y, under, _toolbar.Position.Y - _card.Size.Y - 8);
            _card.Position = pos;
            _leader.Set(at, pos + new Vector2(right ? 0 : _card.Size.X, _card.Size.Y - 14));
        }
        // it takes the place of the domain panel, above an open tray
        _line.Position = new Vector2(l, Mathf.Min(Bottom(_line), above) - _line.Size.Y);
        _bankrupt.Position = center - _bankrupt.Size / 2;
        _ask.Position = center - _ask.Size / 2;
        _pay.Position = center - _pay.Size / 2;
        _warn.Position = new Vector2(center.X - _warn.Size.X / 2, t);
        PlaceMilestone(center.X, t + _stats.Size.Y + 8, r);
    }

    public void SetSpeedButton(GameSpeed s)
    {
        _speed[(int)s].ButtonPressed = true;
        if (TouchMode.On) ShowSpeed(s);
    }
}

/// <summary>The line from a status card to its building.</summary>
public partial class Leader : Control
{
    private Vector2 _from, _to;

    public void Set(Vector2 from, Vector2 to)
    {
        if (from == _from && to == _to) return;
        (_from, _to) = (from, to);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var dark = new Color(0.07f, 0.09f, 0.12f, 0.9f);
        DrawLine(_from, _to, dark, 5, true);
        DrawLine(_from, _to, Colors.White, 2, true);
        DrawCircle(_from, 6, dark);
        DrawCircle(_from, 4, Colors.White);
    }
}

public partial class DemandBars : Control
{
    private float[] _values = [];
    private Color[] _colors = [];

    /// <summary>New heights, each from -1 to 1; false when nothing moved enough to redraw.</summary>
    public bool Set(float[] values, (string key, Color color)[] rows)
    {
        if (_values.Length == values.Length && !values.Where((v, i) => Mathf.Abs(v - _values[i]) > 0.005f).Any()) return false;
        _values = (float[])values.Clone();
        _colors = rows.Select(r => r.color).ToArray();
        QueueRedraw();
        return true;
    }

    public override void _Draw()
    {
        var mid = Mathf.Round(Size.Y / 2);
        DrawLine(new Vector2(0, mid), new Vector2(Size.X, mid), new Color(1, 1, 1, 0.3f), 1);
        if (_values.Length == 0) return;
        var w = Size.X / _values.Length;
        for (var k = 0; k < _values.Length; k++)
        {
            var v = Mathf.Clamp(_values[k], -1, 1) * (mid - 1);
            if (Mathf.Abs(v) < 1) v = v < 0 ? -1 : 1;
            var x = k * w + 2;
            var rect = v >= 0 ? new Rect2(x, mid - v, w - 4, v) : new Rect2(x, mid, w - 4, -v);
            DrawRect(rect, v >= 0 ? _colors[k] : _colors[k].Darkened(0.35f));
        }
    }
}

public partial class MoneyGraph : Control
{
    private readonly List<long> _points = new();

    public void Set(List<long> history, long now)
    {
        _points.Clear();
        _points.AddRange(history);
        _points.Add(now);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.04f));
        if (_points.Count < 2) return;
        long lo = Math.Min(0, _points[0]), hi = 1;
        foreach (var p in _points)
        {
            lo = Math.Min(lo, p);
            hi = Math.Max(hi, p);
        }
        var span = Math.Max(1, hi - lo);
        Vector2 At(int i) => new(i * Size.X / (_points.Count - 1), Size.Y - (float)((_points[i] - lo) / (double)span) * (Size.Y - 8) - 4);
        var zeroY = Size.Y - (float)((0 - lo) / (double)span) * (Size.Y - 8) - 4;
        DrawLine(new Vector2(0, zeroY), new Vector2(Size.X, zeroY), new Color(1, 1, 1, 0.2f), 1);
        var poly = new Vector2[_points.Count + 2];
        for (var i = 0; i < _points.Count; i++) poly[i] = At(i);
        poly[^2] = new Vector2(Size.X, Size.Y);
        poly[^1] = new Vector2(0, Size.Y);
        var rising = _points[^1] >= _points[0];
        var c = rising ? Palette.Good : Palette.Bad;
        DrawColoredPolygon(poly, new Color(c.R, c.G, c.B, 0.18f));
        for (var i = 1; i < _points.Count; i++) DrawLine(At(i - 1), At(i), c, 2.5f, true);
        DrawCircle(At(_points.Count - 1), 4, Colors.White);
    }
}
