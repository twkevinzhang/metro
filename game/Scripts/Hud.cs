using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Icon-first HUD: no explanatory text, numbers and shapes only.</summary>
public partial class Hud : CanvasLayer
{
    private Main _main = null!;
    private Label _riders = null!;
    private TextureRect _ridersIcon = null!;
    private Label _money = null!, _delta = null!, _pop = null!, _jobs = null!, _cars = null!, _clock = null!, _cost = null!;
    private TextureRect _deltaArrow = null!, _dayIcon = null!;
    private DemandBars _demand = null!;
    private PanelContainer _settings = null!;
    private PanelContainer _budget = null!, _bankrupt = null!, _start = null!;
    private PanelContainer _stats = null!, _time = null!, _topRight = null!, _toolbar = null!;
    private MoneyGraph _graph = null!;
    private Label _income = null!, _expense = null!;
    private readonly Dictionary<ZoneType, (HSlider slider, Label value)> _tax = new();
    private HBoxContainer _loanPips = null!;
    private readonly Dictionary<Tool, Button> _toolButtons = new();
    private readonly Button[] _speed = new Button[4];
    private Button _overlay = null!;
    private float _flash;
    private bool _syncingSliders;

    private StatusCard _card = null!;
    private HudData.BuildingInfo? _selected;
    private Leader _leader = null!;
    private Label _edu = null!;
    private readonly List<(Button button, PanelContainer panel)> _flyouts = new();
    private readonly Dictionary<Tool, Button> _cards = new();

    // bus line panel
    private PanelContainer _line = null!;
    private ColorRect _lineSwatch = null!;
    private TextureRect _lineBroken = null!;
    private HSlider _lineBuses = null!;
    private Button _density = null!;
    private Button _lineDelete = null!;
    private Label _lineBusCount = null!, _lineRiders = null!, _lineWaiting = null!, _lineLoadPct = null!, _lineHeadway = null!, _lineUpkeep = null!, _busRiders = null!;
    private TextureRect _busRidersIcon = null!;
    private ProgressBar _lineLoad = null!;
    private int _lineId = -1;

    public bool OverlayOn => _overlay.ButtonPressed;

    public override void _Ready()
    {
        _main = GetParent<Main>();
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = MakeTheme() };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);
        Settings.Changed += ApplyTexts;

        BuildTopLeft(root);
        BuildTopRight(root);
        BuildToolbar(root);
        BuildBudget(root);
        BuildSettings(root);
        BuildInspector(root);
        BuildLine(root);
        BuildBankrupt(root);
        BuildStart(root);

        _cost = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _cost.AddThemeFontSizeOverride("font_size", 18);
        _cost.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
        _cost.AddThemeConstantOverride("outline_size", 6);
        root.AddChild(_cost);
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
        var font = new FontVariation { BaseFont = ThemeDB.FallbackFont, Fallbacks = [cjk] };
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
    internal static StyleBoxFlat Panel(float alpha = 0.82f) => new()
    {
        BgColor = new Color(0.07f, 0.09f, 0.12f, alpha),
        CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
        ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8,
        ShadowColor = new Color(0, 0, 0, 0.25f), ShadowSize = 8,
    };

    private static PanelContainer NewPanel(Control parent, float alpha = 0.82f)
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

    private static Button NewButton(Control parent, string icon, Color? tint = null, int px = 26, bool toggle = false)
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
        var normal = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.04f), CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9, ContentMarginLeft = 9, ContentMarginRight = 9, ContentMarginTop = 8, ContentMarginBottom = 8 };
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(1, 1, 1, 0.14f);
        var pressed = (StyleBoxFlat)normal.Duplicate();
        pressed.BgColor = new Color(0.3f, 0.6f, 1f, 0.45f);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", pressed);
        b.AddThemeStyleboxOverride("hover_pressed", pressed);
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        parent.AddChild(b);
        return b;
    }

    private static string Fmt(long v) => v.ToString("#,0");

    // ---------- layout ----------
    private void BuildTopLeft(Control root)
    {
        var p = _stats = NewPanel(root);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        p.AddChild(row);
        void Both(Control icon, Control label, string key)
        {
            Tip(icon, key);
            Tip(label, key);
        }
        Both(NewIcon(row, "coin", 24, new Color(1f, 0.82f, 0.3f)), _money = NewLabel(row, 24), "money");
        Both(_deltaArrow = NewIcon(row, "arrowUp", 14, Palette.Good), _delta = NewLabel(row, 15), "delta");
        row.AddChild(new VSeparator());
        Both(NewIcon(row, "people", 22), _pop = NewLabel(row, 20), "pop");
        Both(NewIcon(row, "job", 20), _jobs = NewLabel(row, 17, new Color(0.8f, 0.85f, 0.9f)), "jobs");
        Both(NewIcon(row, "car", 20), _cars = NewLabel(row, 17, new Color(0.8f, 0.85f, 0.9f)), "cars");
        Both(_ridersIcon = NewIcon(row, "metro", 20, new Color(0.45f, 0.75f, 1f)), _riders = NewLabel(row, 17, new Color(0.6f, 0.82f, 1f)), "riders");
        Both(_busRidersIcon = NewIcon(row, "bus", 20, Palette.Bus), _busRiders = NewLabel(row, 17, Palette.Bus.Lightened(0.3f)), "busRiders");
        Both(NewIcon(row, "university", 20, new Color(0.72f, 0.6f, 1f)), _edu = NewLabel(row, 17, new Color(0.84f, 0.78f, 1f)), "edu");

        var t = _time = NewPanel(root);
        var trow = new HBoxContainer();
        trow.AddThemeConstantOverride("separation", 6);
        t.AddChild(trow);
        _dayIcon = NewIcon(trow, "sun", 20, new Color(1f, 0.85f, 0.4f));
        _clock = NewLabel(trow, 18);
        Tip(_dayIcon, "clock");
        Tip(_clock, "clock");
        _clock.CustomMinimumSize = new Vector2(96, 0);
        var names = new[] { "pause", "play1", "play2", "play3" };
        var group = new ButtonGroup();
        for (var i = 0; i < 4; i++)
        {
            var speed = (GameSpeed)i;
            _speed[i] = NewButton(trow, names[i], px: 16, toggle: true);
            _speed[i].ButtonGroup = group;
            _speed[i].Pressed += () => _main.SetSpeed(speed);
            Tip(_speed[i], names[i]);
        }
        _speed[1].ButtonPressed = true;
    }

    private void BuildTopRight(Control root)
    {
        var p = _topRight = NewPanel(root);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        p.AddChild(row);
        _demand = new DemandBars { CustomMinimumSize = new Vector2(64, 40) };
        row.AddChild(_demand);
        Tip(_demand, "demand");
        row.AddChild(new VSeparator());
        _overlay = NewButton(row, "traffic", toggle: true);
        Tip(_overlay, "traffic");
        var under = NewButton(row, "underground", toggle: true);
        under.Toggled += on => _main.SetUnderground(on);
        var budget = NewButton(row, "budget", toggle: true);
        budget.Toggled += on => _budget.Visible = on;
        var gear = NewButton(row, "gear", toggle: true);
        gear.Toggled += on => _settings.Visible = on;
        budget.Toggled += on => { if (on) gear.ButtonPressed = false; };
        gear.Toggled += on => { if (on) budget.ButtonPressed = false; };
        var save = NewButton(row, "save");
        save.Pressed += () => _main.SaveCity();
        var load = NewButton(row, "load");
        load.Pressed += () => _main.LoadCity();
        Tip(under, "underground");
        Tip(budget, "budget");
        Tip(gear, "gear");
        Tip(save, "save");
        Tip(load, "load");
    }

    private void BuildToolbar(Control root)
    {
        var p = _toolbar = NewPanel(root);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        p.AddChild(row);
        var group = new ButtonGroup();
        void Add(Tool t, string icon, Color? tint = null)
        {
            var b = NewButton(row, icon, tint, 28, toggle: true);
            b.ButtonGroup = group;
            b.Pressed += () => _main.Tools.SetTool(t);
            _toolButtons[t] = b;
            Tip(b, t.ToString());
        }
        // one toolbar button that opens a tray of buildings to choose from: a picture of each, its name and price
        void Tray(string icon, Color tint, string key, params Tool[] items)
        {
            var g = NewButton(row, icon, tint, 28, toggle: true);
            g.ButtonGroup = group;
            Tip(g, key);
            var fly = NewPanel(root, 0.92f);
            fly.Visible = false;
            var frow = new HBoxContainer();
            frow.AddThemeConstantOverride("separation", 8);
            fly.AddChild(frow);
            var cards = new ButtonGroup();
            foreach (var tool in items)
            {
                var card = NewCard(frow, tool);
                card.ButtonGroup = cards;
                card.Pressed += () => _main.Tools.SetTool(tool);
                _toolButtons[tool] = g;
                _cards[tool] = card;
            }
            g.Pressed += () =>
            {
                var open = !fly.Visible;
                foreach (var (_, other) in _flyouts) other.Visible = false;
                // the group stands for whichever of its buildings was picked last
                if (_toolButtons.GetValueOrDefault(_main.Tools.Tool) != g) _main.Tools.SetTool(cards.GetPressedButton() is { } last ? items[last.GetIndex()] : items[0]);
                fly.Visible = open;
            };
            _flyouts.Add((g, fly));
        }
        Add(Tool.Inspect, "inspect");
        row.AddChild(new VSeparator());
        Add(Tool.Road2, "road2");
        Add(Tool.Road4, "road4");
        Add(Tool.Road6, "road6");
        Add(Tool.OneWay, "oneway");
        row.AddChild(new VSeparator());
        Add(Tool.ZoneR, "zoneR", Palette.ZoneR);
        Add(Tool.ZoneC, "zoneC", Palette.ZoneC);
        Add(Tool.ZoneI, "zoneI", Palette.ZoneI);
        // zone density: lit = low (houses and small shops only), dim = high
        _density = NewButton(row, "density", new Color(0.85f, 0.95f, 0.8f), 28, toggle: true);
        _density.Toggled += on =>
        {
            _density.Modulate = new Color(1, 1, 1, on ? 1 : 0.4f);
            if (_main.Tools.LowDensity != on) _main.Tools.SetLowDensity(on);
        };
        _density.Modulate = new Color(1, 1, 1, 0.4f);
        Tip(_density, "Density");
        row.AddChild(new VSeparator());
        Tray("power", Palette.Power, "Power", Tool.Power);
        Tray("water", Palette.Water, "Water", Tool.Water);
        Tray("sewage", Palette.Sewage, "Sewage", Tool.Sewage);
        Tray("garbage", Palette.Garbage, "Dump", Tool.Dump);
        row.AddChild(new VSeparator());
        var learn = new Color(0.72f, 0.6f, 1f);
        var leaf = new Color(0.5f, 0.85f, 0.45f);
        Tray("university", learn, "Education", Tool.School1, Tool.School2, Tool.University);
        Tray("parkL", leaf, "Parks", Tool.ParkS, Tool.ParkL);
        Tray("police", new Color(0.55f, 0.72f, 1f), "Safety", Tool.Police, Tool.Fire, Tool.Clinic);
        row.AddChild(new VSeparator());
        Tray("metro", new Color(0.45f, 0.75f, 1f), "Metro", Tool.Station);
        Add(Tool.MetroLine, "metroLine", new Color(0.45f, 0.75f, 1f));
        row.AddChild(new VSeparator());
        Tray("busStop", Palette.Bus, "Bus", Tool.BusStop);
        Add(Tool.BusLine, "busLine", Palette.Bus);
        Add(Tool.BusLane, "busLane", new Color(0.95f, 0.45f, 0.36f));
        row.AddChild(new VSeparator());
        Add(Tool.Bulldoze, "bulldoze", new Color(1f, 0.55f, 0.45f));
        _toolButtons[Tool.Inspect].ButtonPressed = true;
    }

    /// <summary>One choice in a build tray: the model itself, its name, what it costs to build and to run.</summary>
    private Button NewCard(Control parent, Tool tool)
    {
        var kind = ToolController.Placed(tool);
        var key = kind?.ToString() ?? tool.ToString();
        var cost = kind is { } k ? Specs.UtilityCost(k) : BusNetwork.StopCost;
        var upkeep = kind is { } u ? Specs.UtilityUpkeep(u) : 0;
        var picture = kind is { } m
            ? Thumbs.Of(this, Models.Build(m), Specs.Size(m) * Grid.CellMeters, new Vector2I(296, 216))
            : Thumbs.Of(this, BusRenderer.Shelter(), 6.4f, new Vector2I(296, 216));

        var b = new Button { ToggleMode = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(164, 186) };
        var normal = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.05f), CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10 };
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(1, 1, 1, 0.13f);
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
            CustomMinimumSize = new Vector2(148, 108),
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
        NewLabel(money, 15, new Color(1f, 0.86f, 0.5f)).Text = Fmt(cost);
        var run = NewLabel(col, 12, new Color(0.72f, 0.76f, 0.82f));
        run.HorizontalAlignment = HorizontalAlignment.Center;
        Localized(() =>
        {
            name.Text = L10n.T(key);
            run.Text = upkeep > 0 ? $"−{Fmt(upkeep)}{L10n.T("perDay")}" : " ";
            b.TooltipText = L10n.Tip(key);
        });
        return b;
    }

    /// <summary>Centre of a tool's toolbar button (development checks).</summary>
    internal Vector2 ToolPoint(Tool t) => _toolButtons[t].GetGlobalRect().GetCenter();

    /// <summary>Press a toolbar button as the mouse would (development checks).</summary>
    internal void PressTool(Tool t) => _toolButtons[t].EmitSignal(BaseButton.SignalName.Pressed);

    public void OnToolChanged(Tool t)
    {
        if (!_toolButtons.TryGetValue(t, out var b)) return;
        b.ButtonPressed = true;
        if (_cards.TryGetValue(t, out var card)) card.ButtonPressed = true;
        foreach (var (button, panel) in _flyouts)
            if (button != b) panel.Visible = false;
    }

    private void BuildBudget(Control root)
    {
        _budget = NewPanel(root, 0.9f);
        _budget.Visible = false;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        _budget.AddChild(col);

        _graph = new MoneyGraph { CustomMinimumSize = new Vector2(360, 140) };
        col.AddChild(_graph);

        var io = new HBoxContainer();
        io.AddThemeConstantOverride("separation", 8);
        col.AddChild(io);
        NewIcon(io, "arrowUp", 14, Palette.Good);
        _income = NewLabel(io, 18, Palette.Good);
        io.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        NewIcon(io, "arrowDown", 14, Palette.Bad);
        _expense = NewLabel(io, 18, Palette.Bad);

        foreach (var (zone, icon, tint) in new[] { (ZoneType.Residential, "zoneR", Palette.ZoneR), (ZoneType.Commercial, "zoneC", Palette.ZoneC), (ZoneType.Industrial, "zoneI", Palette.ZoneI) })
        {
            var r = new HBoxContainer();
            r.AddThemeConstantOverride("separation", 10);
            col.AddChild(r);
            NewIcon(r, icon, 22, tint);
            var s = new HSlider { MinValue = 0, MaxValue = 20, Step = 1, Value = 9, CustomMinimumSize = new Vector2(240, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
            r.AddChild(s);
            var v = NewLabel(r, 18);
            v.CustomMinimumSize = new Vector2(46, 0);
            var z = zone;
            s.ValueChanged += val =>
            {
                if (!_syncingSliders) _main.Host.Enqueue(new SetTax(z, (int)val));
            };
            _tax[zone] = (s, v);
        }

        var loans = new HBoxContainer();
        loans.AddThemeConstantOverride("separation", 10);
        col.AddChild(loans);
        NewIcon(loans, "bank", 22);
        _loanPips = new HBoxContainer();
        loans.AddChild(_loanPips);
        for (var i = 0; i < Specs.MaxLoans; i++)
            _loanPips.AddChild(new ColorRect { CustomMinimumSize = new Vector2(18, 18), Color = new Color(1, 1, 1, 0.15f) });
        loans.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var take = NewButton(loans, "plus", px: 18);
        take.Pressed += () => _main.Host.Enqueue(new TakeLoan());
        var repay = NewButton(loans, "minus", px: 18);
        repay.Pressed += () => _main.Host.Enqueue(new RepayLoan());
    }

    private void BuildSettings(Control root)
    {
        _settings = NewPanel(root, 0.9f);
        _settings.Visible = false;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        _settings.AddChild(col);

        var pan = new HBoxContainer();
        pan.AddThemeConstantOverride("separation", 10);
        col.AddChild(pan);
        Tip(NewIcon(pan, "pan", 22), "pan");
        var s = new HSlider { MinValue = Settings.PanMin, MaxValue = Settings.PanMax, Step = 0.05, Value = Settings.PanSensitivity, CustomMinimumSize = new Vector2(220, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
        pan.AddChild(s);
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
        snd.AddChild(vs);
        var vv = NewLabel(snd, 18);
        vv.CustomMinimumSize = new Vector2(52, 0);
        vv.Text = $"{Settings.Volume * 100:0}";
        vs.ValueChanged += val =>
        {
            Settings.SetVolume((float)val);
            vv.Text = $"{Settings.Volume * 100:0}";
        };

        var q = new HBoxContainer();
        q.AddThemeConstantOverride("separation", 10);
        col.AddChild(q);
        Tip(NewIcon(q, "quality", 22), "quality");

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
            lang.AddChild(b);
        }

        var group = new ButtonGroup();
        for (var i = 0; i < 4; i++)
        {
            var b = new Button { ToggleMode = true, ButtonGroup = group, CustomMinimumSize = new Vector2(52, 32), FocusMode = Control.FocusModeEnum.None, Flat = true };
            var bars = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            bars.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            bars.AddThemeConstantOverride("separation", 3);
            for (var k = 0; k <= 3; k++)
                bars.AddChild(new ColorRect { CustomMinimumSize = new Vector2(6, 6 + k * 4), SizeFlagsVertical = Control.SizeFlags.ShrinkEnd, Color = k <= i ? Colors.White : new Color(1, 1, 1, 0.18f), MouseFilter = Control.MouseFilterEnum.Ignore });
            b.AddChild(bars);
            var level = i;
            b.Toggled += on => b.Modulate = new Color(1, 1, 1, on ? 1 : 0.35f);
            b.ButtonPressed = Settings.Quality == i;
            b.Modulate = new Color(1, 1, 1, b.ButtonPressed ? 1 : 0.35f);
            b.Pressed += () => Settings.SetQuality(level);
            q.AddChild(b);
        }
    }

    private void BuildInspector(Control root)
    {
        _leader = new Leader { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _leader.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_leader);
        _card = new StatusCard { Visible = false };
        root.AddChild(_card);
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
        _line = NewPanel(root, 0.9f);
        _line.Visible = false;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        _line.AddChild(col);

        HBoxContainer Row()
        {
            var r = new HBoxContainer();
            r.AddThemeConstantOverride("separation", 10);
            col.AddChild(r);
            return r;
        }
        static void Spacer(Control r) => r.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });

        var head = Row();
        _lineSwatch = new ColorRect { CustomMinimumSize = new Vector2(44, 22), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        head.AddChild(_lineSwatch);
        _lineBroken = NewIcon(head, "broken", 22, Palette.Bad);
        Spacer(head);
        NewIcon(head, "busStop", 20);
        _lineWaiting = NewLabel(head, 18);
        _lineDelete = NewButton(head, "garbage", new Color(1f, 0.55f, 0.45f), px: 18);
        _lineDelete.Pressed += () => _main.DeleteLine(_lineId);

        var buses = Row();
        NewIcon(buses, "bus", 22, Palette.Bus);
        _lineBuses = new HSlider { MinValue = BusNetwork.MinBuses, MaxValue = BusNetwork.MaxBuses, Step = 1, CustomMinimumSize = new Vector2(220, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
        buses.AddChild(_lineBuses);
        _lineBusCount = NewLabel(buses, 18);
        _lineBusCount.CustomMinimumSize = new Vector2(30, 0);
        _lineBuses.ValueChanged += val =>
        {
            if (!_syncingSliders && _lineId >= 0) _main.Host.Enqueue(new SetLineBuses(_lineId, (int)val));
        };

        var riders = Row();
        NewIcon(riders, "people", 20);
        _lineRiders = NewLabel(riders, 18);
        Spacer(riders);
        _lineLoad = NewBar(riders, 110);
        _lineLoadPct = NewLabel(riders, 16);
        _lineLoadPct.CustomMinimumSize = new Vector2(46, 0);

        var cost = Row();
        NewIcon(cost, "clock", 20);
        _lineHeadway = NewLabel(cost, 18);
        Spacer(cost);
        NewIcon(cost, "coin", 20, new Color(1f, 0.82f, 0.3f));
        _lineUpkeep = NewLabel(cost, 18, Palette.Bad);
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
    }

    private void BuildStart(Control root)
    {
        _start = NewPanel(root, 0.92f);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 24);
        _start.AddChild(row);
        var fresh = NewButton(row, "plus", px: 72);
        fresh.Pressed += () => { _start.Visible = false; _main.NewCity(false); };
        Tip(fresh, "new");
        var demo = NewButton(row, "star", new Color(1f, 0.85f, 0.4f), px: 72);
        demo.Pressed += () => { _start.Visible = false; _main.NewCity(true); };
        Tip(demo, "demo");
        var load = NewButton(row, "load", px: 72);
        load.Pressed += () => { _start.Visible = false; _main.LoadCity(); };
        Tip(load, "load");
    }

    public void HideStart() => _start.Visible = false;

    public void ShowSettings() => _settings.Visible = true;

    public void HideSettings() => _settings.Visible = false;

    /// <summary>Centre of the line panel's delete button (for the automated playtest).</summary>
    public Vector2 LineDeletePoint() => _lineDelete.GetGlobalRect().GetCenter();

    /// <summary>Screen point at a fraction along the bus-count slider (for the automated playtest).</summary>
    public Vector2 LineSliderPoint(float t)
    {
        var r = _lineBuses.GetGlobalRect();
        return new Vector2(r.Position.X + r.Size.X * t, r.Position.Y + r.Size.Y / 2);
    }

    public void SetOverlay(bool on) => _overlay.ButtonPressed = on;

    // ---------- per-frame ----------
    public void Refresh(HudData d, double delta)
    {
        Layout();
        _money.Text = Fmt(d.Money);
        var net = d.Income - d.Expense;
        _delta.Text = d.History.Count > 0 ? Fmt(Math.Abs(net)) : "";
        _deltaArrow.Visible = d.History.Count > 0;
        _deltaArrow.Texture = Icons.Texture(net >= 0 ? "arrowUp" : "arrowDown", 28, net >= 0 ? Palette.Good : Palette.Bad);
        _delta.AddThemeColorOverride("font_color", net >= 0 ? Palette.Good : Palette.Bad);
        _pop.Text = Fmt(d.Population);
        _jobs.Text = Fmt(d.Jobs);
        _cars.Text = Fmt(d.Cars);
        _riders.Text = Fmt(d.Riders);
        _riders.Visible = _ridersIcon.Visible = d.HasMetro;
        _busRiders.Text = Fmt(d.BusRiders);
        _busRiders.Visible = _busRidersIcon.Visible = d.HasBus;
        _edu.Text = $"{d.Education * 100:0}%";
        var h = (int)d.Hour;
        var m = (int)((d.Hour - h) * 60);
        _clock.Text = $"{d.Day}  {h:00}:{m:00}";
        var night = d.Hour < 6 || d.Hour >= 18;
        _dayIcon.Texture = Icons.Texture(night ? "moon" : "sun", 40, night ? new Color(0.75f, 0.82f, 1f) : new Color(1f, 0.85f, 0.4f));
        _demand.Set(d.DemandR, d.DemandC, d.DemandI);

        foreach (var e in d.Events)
            if (e == SimEvent.NotEnoughMoney) _flash = 1;
        _flash = Mathf.Max(0, _flash - (float)delta * 1.5f);
        _money.AddThemeColorOverride("font_color", Colors.White.Lerp(Palette.Bad, _flash));

        if (_budget.Visible)
        {
            _graph.Set(d.History, d.Money);
            _income.Text = Fmt(d.Income);
            _expense.Text = Fmt(d.Expense);
            _syncingSliders = true;
            SyncTax(ZoneType.Residential, d.TaxR);
            SyncTax(ZoneType.Commercial, d.TaxC);
            SyncTax(ZoneType.Industrial, d.TaxI);
            _syncingSliders = false;
            for (var i = 0; i < _loanPips.GetChildCount(); i++)
                ((ColorRect)_loanPips.GetChild(i)).Color = i < d.Loans ? new Color(1f, 0.75f, 0.3f) : new Color(1, 1, 1, 0.15f);
        }

        _bankrupt.Visible = d.Bankrupt;
        _overlay.Disabled = false;

        _card.Visible = _leader.Visible = d.Selected is not null;
        if (d.Selected is { } s)
        {
            _card.Show(s);
            _selected = s;
        }

        if (d.Line is { } line)
        {
            _line.Visible = true;
            _lineId = line.Id;
            _lineSwatch.Color = Palette.BusLine(line.Color);
            _lineBroken.Visible = line.Broken;
            _lineWaiting.Text = Fmt(line.Waiting);
            _syncingSliders = true;
            if ((int)_lineBuses.Value != line.Buses) _lineBuses.Value = line.Buses;
            _syncingSliders = false;
            _lineBusCount.Text = line.Buses.ToString();
            _lineRiders.Text = Fmt(line.Riders);
            _lineLoad.Value = line.AvgLoad;
            ((StyleBoxFlat)_lineLoad.GetThemeStylebox("fill")).BgColor = line.PeakLoad > 0.95f ? Palette.Bad : line.PeakLoad > 0.75f ? Palette.Power : Palette.Good;
            _lineLoadPct.Text = $"{line.AvgLoad * 100:0}%";
            _lineHeadway.Text = line.HeadwayMinutes < 10 ? $"{line.HeadwayMinutes:0.0}" : $"{line.HeadwayMinutes:0}";
            _lineUpkeep.Text = "-" + Fmt(line.Upkeep);
        }
        else
        {
            _line.Visible = false;
            _lineId = -1;
        }

        var tools = _main.Tools;
        if (tools.PreviewCost > 0 && tools.Hover is not null)
        {
            _cost.Visible = true;
            _cost.Text = "-" + Fmt(tools.PreviewCost);
            _cost.AddThemeColorOverride("font_color", tools.PreviewAffordable ? Colors.White : Palette.Bad);
            _cost.Position = GetViewport().GetMousePosition() + new Vector2(18, 12);
        }
        else _cost.Visible = false;
    }

    private void Layout()
    {
        var vp = GetViewport().GetVisibleRect().Size;
        const float m = 16;
        foreach (var p in new[] { _stats, _time, _topRight, _toolbar, _budget, _settings, _line, _bankrupt, _start, _card }) p.Size = Vector2.Zero;
        _stats.Position = new Vector2(m, m);
        _time.Position = new Vector2(m, m + _stats.Size.Y + 8);
        _topRight.Position = new Vector2(vp.X - _topRight.Size.X - m, m);
        _budget.Position = new Vector2(vp.X - _budget.Size.X - m, m + _topRight.Size.Y + 8);
        _settings.Position = new Vector2(vp.X - _settings.Size.X - m, m + _topRight.Size.Y + 8);
        _toolbar.Position = new Vector2((vp.X - _toolbar.Size.X) / 2, vp.Y - _toolbar.Size.Y - m);
        // bottom-left panels sit above the toolbar when the window is too narrow for both
        float Bottom(Control panel) => m + panel.Size.X + 8 > _toolbar.Position.X ? vp.Y - _toolbar.Size.Y - m - 8 : vp.Y - m;
        foreach (var (button, panel) in _flyouts)
        {
            if (!panel.Visible) continue;
            panel.Size = Vector2.Zero;
            var x = button.GlobalPosition.X + button.Size.X / 2 - panel.Size.X / 2;
            panel.Position = new Vector2(Mathf.Clamp(x, m, vp.X - panel.Size.X - m), _toolbar.Position.Y - panel.Size.Y - 8);
        }
        if (_card.Visible && _selected is { } sel)
        {
            // the card floats beside the building it describes, joined to it by a line
            var top = sel.Kind == BuildingKind.Zoned ? sel.Level switch { 1 => 8f, 2 => 20f, _ => 40f } : 14f;
            var world = CivicRenderer.Center(sel.Cell, sel.Size) + new Vector3(0, top, 0);
            var cam = _main.Rig.Camera;
            var at = cam.IsPositionBehind(world) ? new Vector2(vp.X / 2, vp.Y / 2) : cam.UnprojectPosition(world);
            var right = at.X + 70 + _card.Size.X < vp.X - m;
            var pos = new Vector2(right ? at.X + 70 : at.X - 70 - _card.Size.X, at.Y - _card.Size.Y - 40);
            pos.X = Mathf.Clamp(pos.X, m, vp.X - _card.Size.X - m);
            pos.Y = Mathf.Clamp(pos.Y, _time.Position.Y + _time.Size.Y + 8, _toolbar.Position.Y - _card.Size.Y - 8);
            _card.Position = pos;
            _leader.Set(at, pos + new Vector2(right ? 0 : _card.Size.X, _card.Size.Y - 14));
        }
        _line.Position = new Vector2(m, Bottom(_line) - _line.Size.Y);
        _bankrupt.Position = (vp - _bankrupt.Size) / 2;
        _start.Position = (vp - _start.Size) / 2;
    }

    private void SyncTax(ZoneType z, int value)
    {
        var (s, l) = _tax[z];
        if ((int)s.Value != value) s.Value = value;
        l.Text = value + "%";
    }

    public void SetSpeedButton(GameSpeed s) => _speed[(int)s].ButtonPressed = true;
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
    private float _r, _c, _i;

    public void Set(float r, float c, float i)
    {
        if (Mathf.IsEqualApprox(r, _r) && Mathf.IsEqualApprox(c, _c) && Mathf.IsEqualApprox(i, _i)) return;
        (_r, _c, _i) = (r, c, i);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var mid = Size.Y / 2;
        DrawLine(new Vector2(0, mid), new Vector2(Size.X, mid), new Color(1, 1, 1, 0.25f), 1);
        var vals = new[] { _r, _c, _i };
        var cols = new[] { Palette.ZoneR, Palette.ZoneC, Palette.ZoneI };
        var w = Size.X / 3;
        for (var k = 0; k < 3; k++)
        {
            var v = Mathf.Clamp(vals[k], -1, 1) * (mid - 2);
            var rect = v >= 0 ? new Rect2(k * w + 5, mid - v, w - 10, v) : new Rect2(k * w + 5, mid, w - 10, -v);
            DrawRect(rect, cols[k]);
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
