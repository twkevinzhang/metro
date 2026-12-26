using System;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The card that floats next to the selected building: its name, how well-off it is ($ to $$$), how full,
/// and a chip per need that turns red when unmet, and one line that says what the colours ask for.
/// </summary>
public partial class StatusCard : PanelContainer
{
    private static readonly Color Gold = new(1f, 0.82f, 0.3f);
    private static readonly Color Metro = new(0.45f, 0.75f, 1f);
    private static readonly Color Learn = new(0.72f, 0.6f, 1f);
    private static readonly Color Leaf = new(0.5f, 0.85f, 0.45f);

    private TextureRect _icon = null!, _occIcon = null!, _rowIcon = null!, _barIcon = null!, _freightIcon = null!;
    private Skyline _skyline = null!;
    private Label _rich = null!, _poor = null!, _occ = null!, _rowText = null!, _barText = null!, _upkeep = null!, _name = null!, _freight = null!, _exit = null!;
    private ProgressBar _occBar = null!, _bar = null!;
    private Control _outRow = null!, _moodRow = null!, _protestRow = null!;
    private TextureRect _moodIcon = null!;
    private Label _mood = null!;
    private TextureRect _outIcon = null!;
    private Label _out = null!, _protest = null!;
    private Control _occRow = null!, _chipRow = null!, _row = null!, _barRow = null!, _upkeepRow = null!, _wealth = null!, _freightRow = null!, _exitRow = null!, _mendedRow = null!;
    private readonly ColorRect[] _mended = new ColorRect[MoveOut.DaysToReturn];
    private readonly Chip[] _chips = new Chip[12];
    /// <summary>What is missing for the next level, one red badge each.</summary>
    private static readonly (UpgradeNeed need, string icon)[] Missing =
    [
        (UpgradeNeed.Full, "people"), (UpgradeNeed.Demand, "arrowUp"), (UpgradeNeed.Customers, "bag"), (UpgradeNeed.Homes, "zoneR"), (UpgradeNeed.Shop, "zoneC"), (UpgradeNeed.LandValue, "coin"), (UpgradeNeed.Power, "power"),
        (UpgradeNeed.Water, "water"), (UpgradeNeed.Sewage, "sewage"), (UpgradeNeed.Trash, "garbage"),
    ];
    private readonly Control[] _missing = new Control[Missing.Length];
    private Control _growRow = null!, _deliveryRow = null!, _fleetRow = null!;
    private Label _delivery = null!, _served = null!;
    private ProgressBar _deliveryBar = null!;
    private HBoxContainer _fleet = null!;
    private static readonly StyleBoxFlat LorryBusy = Lorry(Palette.Good), LorryFree = Lorry(new Color(1, 1, 1, 0.12f));

    private static StyleBoxFlat Lorry(Color color) =>
        new() { BgColor = color, CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3 };
    private ShopRow _shop = null!;
    private ModeRow _staffModes = null!;
    private CountRow _staffFrom = null!, _schooled = null!, _pupils = null!;
    private Control _talentRow = null!;
    private TextureRect _shortIcon = null!, _campusIcon = null!;
    private Label _short = null!, _campus = null!;

    private Button _close = null!;
    public event Action? Close;
    internal Vector2 ClosePoint => _close.GetGlobalRect().GetCenter();

    private enum Need { Power, Water, Sewage, Trash, Police, Fire, Clinic, School1, School2, University, Park, Shop }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeStyleboxOverride("panel", Hud.Panel(0.9f));
        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        AddChild(col);

        HBoxContainer Row(int gap = 8)
        {
            var r = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            r.AddThemeConstantOverride("separation", gap);
            col.AddChild(r);
            return r;
        }

        var head = Row();
        _icon = Hud.NewIcon(head, "zoneR", 30);
        _skyline = new Skyline { CustomMinimumSize = new Vector2(26, 22), SizeFlagsVertical = SizeFlags.ShrinkEnd };
        head.AddChild(_skyline);
        _name = Hud.NewLabel(head, 16);
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(40, 0) });
        var wealth = new HBoxContainer();
        wealth.AddThemeConstantOverride("separation", 0);
        head.AddChild(wealth);
        _wealth = wealth;
        _rich = Hud.NewLabel(wealth, 24, Gold);
        _poor = Hud.NewLabel(wealth, 24, new Color(1, 1, 1, 0.16f));
        _close = Hud.NewButton(head, "cross", null, 14);
        _close.Pressed += () => Close?.Invoke();

        var occ = Row();
        _occRow = occ;
        _occIcon = Hud.NewIcon(occ, "people", 20);
        _occ = Hud.NewLabel(occ, 17);
        _occ.CustomMinimumSize = new Vector2(78, 0);
        _occBar = Hud.NewBar(occ, 96);
        col.AddChild(_staffFrom = new CountRow(("zoneR", Palette.Good), ("highway", Colors.White)));

        // two rows of badges: what the building cannot do without, then what makes the place better
        var chips = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        chips.AddThemeConstantOverride("separation", 6);
        col.AddChild(chips);
        _chipRow = chips;
        var rows = new[] { new HBoxContainer(), new HBoxContainer() };
        foreach (var r in rows)
        {
            r.MouseFilter = MouseFilterEnum.Ignore;
            r.AddThemeConstantOverride("separation", 6);
            chips.AddChild(r);
        }
        var icons = new[] { "power", "water", "sewage", "garbage", "police", "fire", "clinic", "school1", "school2", "university", "parkS", "zoneC" };
        var safe = new Color(0.55f, 0.72f, 1f);
        var tints = new[] { Palette.Power, Palette.Water, Palette.Sewage, Palette.Garbage, safe, new Color(1f, 0.55f, 0.3f), new Color(0.4f, 0.85f, 0.75f), Learn, Learn, Learn, Leaf, Palette.ZoneC };
        for (var i = 0; i < _chips.Length; i++)
        {
            _chips[i] = new Chip(icons[i], tints[i]);
            rows[i < (int)Need.Clinic + 1 ? 0 : 1].AddChild(_chips[i]);
        }

        var grow = Row(5);
        _growRow = grow;
        Hud.NewIcon(grow, "levelUp", 20, new Color(1, 1, 1, 0.55f));
        for (var i = 0; i < _missing.Length; i++)
        {
            var dot = new PanelContainer { MouseFilter = MouseFilterEnum.Pass };
            dot.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Palette.Bad, CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12, ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 4, ContentMarginBottom = 4 });
            grow.AddChild(_missing[i] = dot);
            Hud.NewIcon(dot, Missing[i].icon, 15, Colors.White);
        }

        var row = Row();
        _row = row;
        _rowIcon = Hud.NewIcon(row, "car", 20);
        _rowText = Hud.NewLabel(row, 17);

        var mood = Row();
        _moodRow = mood;
        _moodIcon = Hud.NewIcon(mood, "smile", 20);
        _mood = Hud.NewLabel(mood, 17);

        var outing = Row();
        _outRow = outing;
        _outIcon = Hud.NewIcon(outing, "parkL", 20);
        _out = Hud.NewLabel(outing, 17);

        var freight = Row();
        _freightRow = freight;
        _freightIcon = Hud.NewIcon(freight, "truck", 20);
        _freight = Hud.NewLabel(freight, 17);

        // a logistics park: loads in its yard, its lorries with those that are busy filled in, and the malls they went to
        var delivery = Row();
        _deliveryRow = delivery;
        Hud.NewIcon(delivery, "box", 20);
        _delivery = Hud.NewLabel(delivery, 17);
        _delivery.CustomMinimumSize = new Vector2(78, 0);
        _deliveryBar = Hud.NewBar(delivery, 96);
        var fleet = Row();
        _fleetRow = fleet;
        Hud.NewIcon(fleet, "truck", 20);
        _fleet = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _fleet.AddThemeConstantOverride("separation", 4);
        fleet.AddChild(_fleet);
        Hud.NewIcon(fleet, "zoneC", 18, Palette.ZoneC);
        _served = Hud.NewLabel(fleet, 16);

        var bar = Row();
        _barRow = bar;
        _barIcon = Hud.NewIcon(bar, "people", 20);
        _bar = Hud.NewBar(bar, 150);
        _barText = Hud.NewLabel(bar, 16);
        col.AddChild(_staffModes = new ModeRow(walkers: true));
        // a home: who has got how far at school. A school: who waits, who is out of reach, who is through tomorrow
        col.AddChild(_schooled = new CountRow(("people", new Color(1, 1, 1, 0.55f)), ("school1", Learn), ("school2", Learn), ("university", Learn)));
        col.AddChild(_pupils = new CountRow(("clock", Colors.White), ("cross", Palette.Bad.Lightened(0.3f)), ("levelUp", Palette.Good)));
        // a firm that asks for schooling: the posts it cannot fill, and what a university nearby adds
        var talent = Row();
        _talentRow = talent;
        _shortIcon = Hud.NewIcon(talent, "school2", 20, Palette.Bad.Lightened(0.3f));
        _short = Hud.NewLabel(talent, 16, Palette.Bad.Lightened(0.3f));
        _campusIcon = Hud.NewIcon(talent, "university", 20, Learn);
        _campus = Hud.NewLabel(talent, 16, Gold);

        col.AddChild(_shop = new ShopRow());

        var exit = Row();
        _exitRow = exit;
        Hud.NewIcon(exit, "cross", 20);
        _exit = Hud.NewLabel(exit, 15, Palette.Bad.Lightened(0.3f));

        // derelict: a square for each good day it takes to come back
        var mended = Row();
        _mendedRow = mended;
        Hud.NewIcon(mended, "levelUp", 18, Palette.Good);
        for (var i = 0; i < _mended.Length; i++)
            mended.AddChild(_mended[i] = new ColorRect { CustomMinimumSize = new Vector2(16, 16), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore });

        _hint = Hud.NewLabel(col, 14);
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.CustomMinimumSize = new Vector2(210, 0);

        // people hold the road at the door: nothing is paid
        var held = Row();
        _protestRow = held;
        Hud.NewIcon(held, "coin", 18, Gold);
        Hud.NewLabel(held, 16).Text = "0";
        Hud.NewIcon(held, "protest", 18, Palette.Bad.Lightened(0.3f));
        _protest = Hud.NewLabel(held, 15, Palette.Bad.Lightened(0.3f));

        var up = Row();
        _upkeepRow = up;
        Hud.NewIcon(up, "coin", 18, Gold);
        _upkeep = Hud.NewLabel(up, 16, Palette.Bad.Lightened(0.25f));

        _commutes = new Button { FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 32), Icon = Icons.Texture("walk", 40, Colors.White) };
        _commutes.AddThemeFontSizeOverride("font_size", 15);
        _commutes.AddThemeConstantOverride("icon_max_width", 20);
        _commutes.Pressed += () => OpenCommutes?.Invoke();
        col.AddChild(_commutes);

        // a service building can be moved, and leads to the map of its domain
        var deeds = Row(6);
        _deeds = deeds;
        _move = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(40, 32), IconAlignment = HorizontalAlignment.Center, Icon = Icons.Texture("move", 40, Colors.White) };
        _move.AddThemeConstantOverride("icon_max_width", 20);
        _move.Pressed += () => Move?.Invoke(_id);
        _map = new Button { Flat = false, FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 32) };
        _map.AddThemeFontSizeOverride("font_size", 15);
        _map.AddThemeConstantOverride("icon_max_width", 20);
        var box = new StyleBoxFlat { BgColor = new Color(0.3f, 0.6f, 1f, 0.3f), CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7, ContentMarginLeft = 10, ContentMarginRight = 10 };
        var over = (StyleBoxFlat)box.Duplicate();
        over.BgColor = new Color(0.3f, 0.6f, 1f, 0.55f);
        _map.AddThemeStyleboxOverride("normal", box);
        _map.AddThemeStyleboxOverride("hover", over);
        _map.AddThemeStyleboxOverride("pressed", over);
        foreach (var (state, style) in new[] { ("normal", box), ("hover", over), ("pressed", over) })
        {
            _move.AddThemeStyleboxOverride(state, style);
            _commutes.AddThemeStyleboxOverride(state, style);
        }
        _map.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _map.Pressed += () => OpenMap?.Invoke(_domain);
        deeds.AddChild(_map);
        deeds.AddChild(_move);
    }

    /// <summary>The player asked for the domain map of the building shown.</summary>
    public event Action<Domain>? OpenMap;
    /// <summary>The player asked how the staff of the building shown come in.</summary>
    public event Action? OpenCommutes;
    internal Vector2 CommutesPoint => _commutes.GetGlobalRect().GetCenter();
    /// <summary>The player wants to carry the building shown somewhere else.</summary>
    public event Action<int>? Move;
    internal bool ShopBadgeIsRed => _chips[(int)Need.Shop] is { Visible: true, IsBad: true };
    internal Vector2 MovePoint => _move.GetGlobalRect().GetCenter();
    private Button _map = null!, _move = null!, _commutes = null!;
    private Control _deeds = null!;
    private int _id = -1;
    private Domain _domain;
    private int _mapLanguage = -1;

    private Label _hint = null!;
    private static readonly Color Urgent = Palette.Bad.Lightened(0.35f), Soon = new(1f, 0.86f, 0.4f), Calm = Palette.Good.Lightened(0.25f), Plain = new(0.78f, 0.82f, 0.88f);

    /// <summary>The most pressing thing about the building, as one line to act on; null when the card says it already.</summary>
    private static (string text, Color tone)? Advice(HudData.BuildingInfo s)
    {
        static (string, Color) Say(string key, Color tone, string about = "") => (string.Format(L10n.T("hint." + key), about), tone);
        if (s.Kind != BuildingKind.Zoned)
        {
            if (s.Use < 0) return null;
            if (s.TurnedAway > 0) return Say("park.full", Soon, s.TurnedAway.ToString("#,0"));
            var name = L10n.T(s.Kind.ToString());
            return s.Use > 1 ? Say("over", Urgent, name) : s.Use > 0.8f ? Say("near", s.Use > 0.95f ? Urgent : Soon, name) : Say("enough", Calm, name);
        }
        if (s.Abandoned) return Say("abandoned", Plain);
        // the row above names the reason in words
        if (s.Vacant ? s.Block != IndustryBlock.None : s.Exit != ExitReason.None) return null;
        if (!s.Powered) return Say("power", Urgent);
        if (!s.Watered) return Say("water", Urgent);
        if (!s.Sewered) return Say("sewage", Urgent);
        if (s.Vacant) return null;
        if (s.TrashPile) return Say("trash", Urgent);
        var home = s.Zone == ZoneType.Residential;
        if (home && s.Commute > MoveOut.HomeCommuteMinutes) return Say("commute", Urgent);
        if (!home && s.Occupants > 0 && s.Attendance < 0.5f) return Say("staff", Urgent);
        if (s.Industry != IndustryKind.None && IndustrySpecs.RunsLorries(s.Industry) && SimWorld.FreightScoreOf(s.FreightRatio) < 0.35f) return Say("freight", Urgent);
        if (s.NeedsServices)
        {
            if (s.Police <= 0) return Say("service", Urgent, L10n.T(nameof(BuildingKind.PoliceStation)));
            if (s.Fire <= 0) return Say("service", Urgent, L10n.T(nameof(BuildingKind.FireStation)));
            if (home && s.Clinic <= 0) return Say("service", Urgent, L10n.T(nameof(BuildingKind.Clinic)));
        }
        if (home && s.NeedsServices && s.Leisure < 0.8f) return Say("stayin", s.Leisure < 0.5f ? Urgent : Soon);
        if (s.Mall && s.EmptyYesterday > 0 && s.EmptyYesterday * 5 >= Math.Max(0, s.Customers))
            return (L10n.T(!s.HasLoads ? "tip.unstocked.cut" : s.OutsideShare > 0.5f ? "tip.unstocked.park" : "tip.unstocked.road"), Urgent);
        if (s.DaysToShrink > 0) return Say(s.Level > 1 ? "quiet" : "quiet.last", Urgent, s.DaysToShrink.ToString());
        if (s.Mall && s.CustomerRate >= CommerceSpecs.FullRate) return Say("crowded", Calm);
        if (home && !s.ShopNear && (s.Needs & ~UpgradeNeed.Shop) == 0) return Say("shop", Soon);
        if (s.Occupants < s.Capacity * 0.5f) return Say("empty", Soon);
        if (s.Needs == UpgradeNeed.None) return s.GoodDaysToGo < 0 ? Say("fine", Calm) : s.GoodDaysToGo == 0 ? Say("grow.soon", Calm) : Say("grow.days", Calm, s.GoodDaysToGo.ToString());
        var missing = new System.Collections.Generic.List<string>();
        foreach (var (need, _) in Missing)
            if ((s.Needs & need) != 0) missing.Add(L10n.T("grow." + need));
        return Say("grow", Plain, string.Join(L10n.T("hint.and"), missing));
    }

    private static void Fill(ProgressBar bar, float value, Color color)
    {
        bar.Value = value;
        ((StyleBoxFlat)bar.GetThemeStylebox("fill")).BgColor = color;
    }

    /// <summary>A square for each lorry, filled while it is busy.</summary>
    private void ShowFleet(int busy, int all)
    {
        for (var i = _fleet.GetChildCount(); i < all; i++) _fleet.AddChild(new Panel { CustomMinimumSize = new Vector2(12, 12), MouseFilter = MouseFilterEnum.Ignore });
        for (var i = 0; i < _fleet.GetChildCount(); i++)
        {
            var lorry = _fleet.GetChild<Panel>(i);
            lorry.Visible = i < all;
            lorry.AddThemeStyleboxOverride("panel", i < busy ? LorryBusy : LorryFree);
        }
    }

    public void Show(HudData.BuildingInfo s)
    {
        var firm = s.Industry != IndustryKind.None;
        var domain = firm ? Domain.Industry : Domains.Of(s.Kind);
        _map.Visible = domain != Domain.None;
        _id = s.Id;
        _commutes.Visible = s.Kind == BuildingKind.Zoned && s is { Abandoned: false, Vacant: false, Occupants: > 0 } && (s.Zone != ZoneType.Residential || s.HasWorkers);
        _commutes.Text = " " + L10n.T("card.commutes");
        _move.Visible = s.Kind is not (BuildingKind.Zoned or BuildingKind.MetroPortal);
        _move.TooltipText = L10n.T("card.move.d");
        _deeds.Visible = _map.Visible || _move.Visible;
        if (domain != _domain || _mapLanguage != Settings.Language)
        {
            _domain = domain;
            _mapLanguage = Settings.Language;
            if (domain != Domain.None)
            {
                var (mapIcon, mapTint) = Domains.Look(domain);
                _map.Icon = Icons.Texture(mapIcon, 40, mapTint);
                _map.Text = " " + string.Format(L10n.T("card.openMap"), L10n.T("domain." + domain));
                _map.TooltipText = L10n.T("card.openMap.d");
            }
        }
        var zoned = s.Kind == BuildingKind.Zoned;
        // land set aside for nothing could still become homes
        var home = zoned && (s.Zone == ZoneType.Residential || s.Vacant && s.Zone == ZoneType.None);
        var (icon, tint) = s.Kind switch
        {
            BuildingKind.PowerPlant => ("power", Palette.Power),
            BuildingKind.WaterPump => ("water", Palette.Water),
            BuildingKind.SewagePlant => ("sewage", Palette.Sewage),
            BuildingKind.GarbageDump => ("garbage", Palette.Garbage),
            BuildingKind.BusDepot => ("bus", Palette.Bus),
            BuildingKind.MetroStation or BuildingKind.MetroPortal => ("metro", Metro),
            BuildingKind.ElementarySchool => ("school1", Learn),
            BuildingKind.HighSchool => ("school2", Learn),
            BuildingKind.University => ("university", Learn),
            BuildingKind.SmallPark => ("parkS", Leaf),
            BuildingKind.LargePark => ("parkL", Leaf),
            BuildingKind.Playground => ("parkS", Leaf),
            BuildingKind.SportsPark or BuildingKind.AmusementPark => ("parkL", Leaf),
            BuildingKind.PoliceStation => ("police", new Color(0.55f, 0.72f, 1f)),
            BuildingKind.FireStation => ("fire", new Color(1f, 0.55f, 0.3f)),
            BuildingKind.Clinic => ("clinic", new Color(0.4f, 0.85f, 0.75f)),
            _ => s.Zone switch { ZoneType.Residential => ("zoneR", Palette.ZoneR), ZoneType.Commercial => ("zoneC", Palette.ZoneC), _ => ("zoneI", Palette.Industry(s.Industry)) },
        };
        if (s.Vacant && s.Zone == ZoneType.None) (icon, tint) = ("land", new Color(0.7f, 0.76f, 0.66f));
        if (s.Abandoned) (icon, tint) = ("abandoned", new Color(0.62f, 0.62f, 0.65f));
        _icon.Texture = Icons.Texture(icon, 60, tint);

        _wealth.Visible = _chipRow.Visible = zoned;
        _skyline.Visible = _occRow.Visible = zoned && !s.Vacant;
        // hovering a row says what it measures
        void Hint(Control c, string key)
        {
            c.MouseFilter = MouseFilterEnum.Pass;
            c.TooltipText = L10n.T(key);
        }
        Hint(_skyline, "card.level");
        Hint(_wealth, "card.value");
        _wealth.TooltipText = string.Format(L10n.T("card.value"), Mathf.RoundToInt(Specs.LandTax[Specs.LandTier(s.LandValue) - 1] * 100));
        Hint(_occRow, "card.occupants");
        Hint(_row, "card.commute");
        Hint(_freightRow, "card.freight");
        Hint(_outRow, "card.outings");
        Hint(_moodRow, "card.happiness");
        Hint(_protestRow, "card.tax");
        Hint(_deliveryRow, "supply.waiting");
        Hint(_fleetRow, "supply.fleet");
        Hint(_exitRow, s.Vacant ? "card.block" : s.Abandoned ? "card.closed" : "card.exit");
        Hint(_barRow, zoned ? "card.attendance" : "card.use");
        Hint(_upkeepRow, "card.upkeep");
        Hint(_growRow, "card.grow");
        _name.Text = L10n.T(!zoned ? s.Kind.ToString()
            : firm ? IndustryPanel.KeyOf(s.Industry)
            : s.Zone == ZoneType.None ? "card.land"
            : (home ? "ZoneR" : "ZoneC") + (s.Low ? ".low" : ".high"));
        if (s.Vacant && s.Zone != ZoneType.None) _name.Text += L10n.T("card.vacant");
        _row.Visible = (home || firm) && !s.Abandoned && s.Commute > 0;
        _moodRow.Visible = home && !s.Vacant && !s.Abandoned && s.Happiness >= 0;
        if (_moodRow.Visible)
        {
            var tone = Hud.MoodTone(s.Happiness);
            _mood.Text = $"{Hud.MoodPercent(s.Happiness)}%";
            _mood.AddThemeColorOverride("font_color", tone);
            _moodIcon.Texture = Icons.Texture(Hud.Face(s.Happiness), 40, tone);
        }
        _protestRow.Visible = zoned && s.InProtest && !s.Vacant && !s.Abandoned;
        if (_protestRow.Visible) _protest.Text = L10n.T("card.protest");
        _outRow.Visible = home && !s.Vacant && !s.Abandoned && s.Occupants > 0;
        if (_outRow.Visible)
        {
            // in steps: every shade is a picture that is kept
            var tone = Domains.Grade(MathF.Round(s.Leisure * 10) / 10).Lightened(0.15f);
            _out.Text = $"{s.OutShare * 100:0}%";
            _out.AddThemeColorOverride("font_color", tone);
            _outIcon.Texture = Icons.Texture("parkL", 40, tone);
        }
        _freightRow.Visible = firm && !s.Vacant && !s.Abandoned && IndustrySpecs.RunsLorries(s.Industry);
        if (_freightRow.Visible)
        {
            var tone = Domains.Grade(SimWorld.FreightScoreOf(s.FreightRatio)).Lightened(0.15f);
            _freight.Text = $"{Math.Max(1, s.FreightRatio):0.0}×";
            _freight.AddThemeColorOverride("font_color", tone);
            _freightIcon.Texture = Icons.Texture("truck", 40, tone);
        }
        _deliveryRow.Visible = _fleetRow.Visible = firm && s.Industry == IndustryKind.Logistics && !s.Vacant && !s.Abandoned;
        if (_deliveryRow.Visible)
        {
            _delivery.Text = $"{s.Waiting} / {s.WaitingCap}";
            Fill(_deliveryBar, s.WaitingCap > 0 ? Mathf.Min(1, s.Waiting / (float)s.WaitingCap) : 0, s.Waiting >= s.WaitingCap ? Palette.Power : Palette.Good);
            ShowFleet(s.LorriesBusy, s.Lorries);
            _served.Text = s.ServedMalls.ToString();
        }
        _exitRow.Visible = s.Vacant ? s.Block != IndustryBlock.None : s.Exit != ExitReason.None;
        if (_exitRow.Visible) _exit.Text = L10n.T(s.Vacant ? "block." + s.Block : "exit." + s.Exit);
        _mendedRow.Visible = s.Abandoned;
        Hint(_mendedRow, "card.mended");
        for (var i = 0; i < _mended.Length; i++) _mended[i].Color = i < s.MendedDays ? Palette.Good : new Color(1, 1, 1, 0.18f);
        _upkeepRow.Visible = !zoned;
        _growRow.Visible = zoned && !s.Abandoned && s.Needs != UpgradeNeed.None;
        for (var i = 0; i < _missing.Length; i++)
        {
            _missing[i].Visible = (s.Needs & Missing[i].need) != 0;
            _missing[i].TooltipText = L10n.T("grow." + Missing[i].need);
        }
        _barRow.Visible = false;
        _staffModes.Show(zoned && !home && !s.Vacant && !s.Abandoned ? s.CameBy : null, "card.commuters");
        _staffFrom.ShowShares(s.StaffFrom, "card.staffFrom");
        _schooled.Show(s.Schooled, "card.schooled");
        _pupils.Show(s.School is { } stage ? [stage.Waiting, stage.OutOfReach, stage.GraduatingTomorrow] : null, "card.pupils");
        _talentRow.Visible = s.Short > 0 || s.Campus;
        if (_talentRow.Visible)
        {
            _shortIcon.Visible = _short.Visible = s.Short > 0;
            _shortIcon.Texture = Icons.Texture(s.Wanted == Schooling.University ? "university" : "school2", 40, Palette.Bad.Lightened(0.3f));
            _short.Text = "−" + s.Short.ToString("#,0");
            _campusIcon.Visible = _campus.Visible = s.Campus;
            _campus.Text = $"+{(TaxRules.CampusTax - 1) * 100:0}%";
            _talentRow.TooltipText = string.Join("\n", new[]
            {
                s.Short > 0 ? string.Format(L10n.T("card.short"), L10n.T("schooled." + (int)s.Wanted), s.Short) : null,
                s.Campus ? L10n.T("card.campus") : null,
            }.Where(t => t is not null));
        }
        _shop.Show(s);
        var advice = Advice(s);
        _hint.Visible = advice is not null;
        if (advice is var (say, tone2))
        {
            _hint.Text = say;
            _hint.AddThemeColorOverride("font_color", tone2);
        }
        if (zoned)
        {
            _skyline.Set(s.Level);
            var tier = Specs.LandTier(s.LandValue);
            _rich.Text = new string('$', tier);
            _poor.Text = new string('$', 3 - tier);
            _occIcon.Texture = Icons.Texture(home ? "people" : "job", 40);
            _occ.Text = $"{s.Occupants} / {s.Capacity}";
            var full = s.Capacity > 0 ? s.Occupants / (float)s.Capacity : 0;
            Fill(_occBar, full, Palette.Bad.Lerp(Palette.Good, Mathf.Clamp(full * 1.4f, 0, 1)));

            _chips[(int)Need.Power].Set(s.Powered ? Chip.State.Ok : Chip.State.Bad);
            _chips[(int)Need.Water].Set(s.Watered ? Chip.State.Ok : Chip.State.Bad);
            _chips[(int)Need.Sewage].Set(s.Sewered ? Chip.State.Ok : Chip.State.Bad);
            _chips[(int)Need.Trash].Set(!s.Vacant, s.TrashPile ? Chip.State.Bad : Chip.State.Ok);
            // a missing service is a fault only once the city is big enough to need it
            Chip.State Service(float cover) => cover > 0.5f ? Chip.State.Ok : cover > 0 ? Chip.State.Part : s.NeedsServices ? Chip.State.Bad : Chip.State.Off;
            _chips[(int)Need.Police].Set(Service(s.Police));
            _chips[(int)Need.Fire].Set(Service(s.Fire));
            _chips[(int)Need.Clinic].Set(home, Service(s.Clinic));
            _chips[(int)Need.School1].Set(home, s.Elementary > 0.5f ? Chip.State.Ok : s.Elementary > 0 ? Chip.State.Part : Chip.State.Off);
            _chips[(int)Need.School2].Set(home, s.HighSchool > 0.5f ? Chip.State.Ok : s.HighSchool > 0 ? Chip.State.Part : Chip.State.Off);
            _chips[(int)Need.University].Set(home, s.University > 0.5f ? Chip.State.Ok : s.University > 0 ? Chip.State.Part : Chip.State.Off);
            _chips[(int)Need.Park].Set(s.Zone != ZoneType.Industrial, s.Park > 0 ? Chip.State.Ok : Chip.State.Off);
            _chips[(int)Need.Shop].Set(home, s.ShopNear ? Chip.State.Ok : s.Vacant ? Chip.State.Off : Chip.State.Bad);

            if (_row.Visible)
            {
                _rowText.Text = $"{s.Commute:0}′";
                var c = s.Commute > MoveOut.HomeCommuteMinutes ? Palette.Bad : s.Commute > 20 ? Palette.Power : Palette.Good;
                _rowText.AddThemeColorOverride("font_color", c);
                _rowIcon.Texture = Icons.Texture(s.Commute > MoveOut.HomeCommuteMinutes ? "jam" : "car", 40, c);
            }
            if (!home && !s.Vacant && !s.Abandoned)
            {
                // how many of the staff or shoppers made it in
                _barRow.Visible = true;
                _barIcon.Texture = Icons.Texture(s.Attendance < 0.3f ? "empty" : "people", 40);
                Fill(_bar, s.Attendance, Palette.Bad.Lerp(Palette.Good, s.Attendance));
                _barText.Text = $"{s.Attendance * 100:0}%";
            }
        }
        else
        {
            _upkeep.Text = "-" + s.Upkeep.ToString("#,0");
            if (s.Use >= 0)
            {
                _barRow.Visible = true;
                var school = s.Kind is BuildingKind.ElementarySchool or BuildingKind.HighSchool or BuildingKind.University
                    or BuildingKind.PoliceStation or BuildingKind.FireStation or BuildingKind.Clinic || Specs.IsPark(s.Kind);
                _barIcon.Texture = Icons.Texture(school ? "people" : icon, 40, school ? Colors.White : tint);
                // a plant running near its limit is a warning; a full school is a good thing, and one with people waiting for a seat no alarm
                var color = s.School is { } seats ? seats.Waiting > 0 ? Palette.Power : Palette.Good
                    : s.Use > 0.95f ? Palette.Bad : s.Use > 0.8f ? Palette.Power : Palette.Good;
                Fill(_bar, Mathf.Clamp(s.Use, 0, 1), color);
                _barText.Text = s.School is { } pupils ? $"{pupils.Studying:#,0}／{pupils.Seats:#,0}" : $"{Mathf.Min(s.Use, 9.99f) * 100:0}%";
            }
        }
    }

    /// <summary>A little building of three stacked floors; the lit ones, from the ground up, are the building's size class.</summary>
    private sealed partial class Skyline : Control
    {
        private int _level;

        public void Set(int level)
        {
            if (level == _level) return;
            _level = level;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var floor = (Size.Y - 4) / 3f;
            var wide = Mathf.Min(Size.X, 22f);
            for (var i = 0; i < 3; i++)
            {
                var lit = i < _level;
                var c = lit ? new Color(0.85f, 0.9f, 0.96f) : new Color(1, 1, 1, 0.16f);
                var y = Size.Y - (i + 1) * floor - i * 2;
                DrawRect(new Rect2(0, y, wide, floor), c);
                // windows cut into a lit floor
                if (lit)
                    for (var k = 0; k < 3; k++)
                        DrawRect(new Rect2(3 + k * (wide - 4) / 3f, y + floor * 0.3f, (wide - 4) / 3f - 3, floor * 0.4f), new Color(0.1f, 0.13f, 0.17f));
            }
        }
    }

    /// <summary>A round badge: coloured icon on a dark disc when fine, white on red when not, faint when absent.</summary>
    private sealed partial class Chip : Control
    {
        public enum State { Ok, Part, Off, Bad }

        private readonly string _name;
        private readonly Color _tint;
        private State _state = (State)(-1);

        public Chip(string name, Color tint)
        {
            _name = name;
            _tint = tint;
            CustomMinimumSize = new Vector2(30, 30);
            MouseFilter = MouseFilterEnum.Pass;
        }

        public bool IsBad => _state == State.Bad;

        public void Set(State s) => Set(true, s);

        public void Set(bool shown, State s)
        {
            Visible = shown;
            TooltipText = $"{L10n.T("need." + _name)}：{L10n.T("state." + s)}";
            if (s == _state) return;
            _state = s;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var mid = Size / 2;
            var (disc, ink) = _state switch
            {
                State.Bad => (Palette.Bad, Colors.White),
                State.Ok => (new Color(1, 1, 1, 0.1f), _tint),
                State.Part => (new Color(1, 1, 1, 0.1f), new Color(_tint, 0.55f)),
                _ => (new Color(1, 1, 1, 0.05f), new Color(1, 1, 1, 0.2f)),
            };
            DrawCircle(mid, 15, disc);
            if (_state == State.Ok) DrawArc(mid, 14, 0, Mathf.Tau, 40, new Color(Palette.Good, 0.9f), 1.5f, true);
            DrawTextureRect(Icons.Texture(_name, 40, new Color(ink.R, ink.G, ink.B)), new Rect2(mid - new Vector2(9, 9), new Vector2(18, 18)), false, new Color(1, 1, 1, ink.A));
        }
    }
}
