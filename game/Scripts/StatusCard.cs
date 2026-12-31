using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The card that floats next to the selected building. First how it is doing and what to do about it, on a band in the
/// colour of the news; then its figures by subject, each with its name; then the services it has, the lacking ones in red.
/// </summary>
public partial class StatusCard : PanelContainer
{
    private const float Wide = 320, Side = 14;
    private static readonly Color Gold = new(1f, 0.82f, 0.3f);
    private static readonly Color Metro = new(0.45f, 0.75f, 1f);
    private static readonly Color Learn = new(0.72f, 0.6f, 1f);
    private static readonly Color Leaf = new(0.5f, 0.85f, 0.45f);
    private static readonly Color Urgent = Palette.Bad.Lightened(0.25f), Soon = new(1f, 0.86f, 0.4f), Calm = Palette.Good.Lightened(0.15f), Plain = new(0.78f, 0.82f, 0.88f);

    private TextureRect _icon = null!;
    private Label _name = null!, _say = null!, _todo = null!;
    private Skyline _skyline = null!;
    private Control _band = null!, _services = null!;
    private readonly StyleBoxFlat _bandBox = new() { ContentMarginLeft = Side, ContentMarginRight = Side, ContentMarginTop = 7, ContentMarginBottom = 8 };

    // derelict
    private FactRow _closed = null!, _mended = null!, _noPower = null!, _noWater = null!;
    private readonly System.Collections.Generic.Dictionary<ExitReason, FactRow> _trends = [];
    // homes
    private FactRow _residents = null!, _happiness = null!, _homeCommute = null!, _outings = null!;
    private SplitRow _homeWays = null!, _schooled = null!;
    // malls
    private FactRow _customers = null!, _outsiders = null!, _stock = null!, _empty = null!;
    private SplitRow _customerWays = null!, _suppliers = null!;
    // firms with lorries
    private FactRow _freight = null!, _waiting = null!, _fleet = null!, _served = null!, _exports = null!;
    // wherever people work
    private FactRow _staff = null!, _attendance = null!, _staffCommute = null!, _short = null!, _campus = null!;
    private SplitRow _staffWays = null!, _staffFrom = null!;
    // public buildings
    private FactRow _use = null!, _queue = null!, _outOfReach = null!, _graduates = null!, _upkeep = null!;
    private FactRow _bustle = null!, _glad = null!, _grow = null!, _tax = null!;
    private Label _either = null!;
    // the two landmarks
    private FactRow _guests = null!, _towers = null!, _fairOn = null!, _fairIn = null!, _fairMissed = null!, _fairTakings = null!, _fairMinutes = null!, _fairNext = null!;
    private FactRow _nightNow = null!, _nightLast = null!, _nightMissed = null!, _loadsIn = null!, _loadsLate = null!, _marketTakings = null!;
    private FactRow _railPlaces = null!, _railOut = null!, _railIn = null!, _flown = null!, _portTakings = null!;
    private SplitRow _nightWays = null!, _flownWays = null!;
    // spaces for cars
    private FactRow _spaces = null!, _spacesPeak = null!, _spacesStopped = null!, _spacesRode = null!, _spacesBalance = null!, _spacesNear = null!, _spacesMissed = null!, _spacesHomes = null!, _homeCars = null!;
    private FactRow _service = null!, _pointLoads = null!, _pointGarbage = null!, _pointServes = null!;
    // coach terminals
    private SliderRow _coaches = null!, _coachesRush = null!;
    private FactRow _coachRiders = null!, _coachOutside = null!, _coachHere = null!, _coachBalance = null!;
    private readonly Chip[] _chips = new Chip[12];
    /// <summary>The groups of rows, each with a line above it once something stands before it.</summary>
    private readonly System.Collections.Generic.List<(Control Rule, VBoxContainer Rows)> _groups = [];

    private static readonly UpgradeNeed[] Missing =
        [UpgradeNeed.Full, UpgradeNeed.Demand, UpgradeNeed.Customers, UpgradeNeed.Homes, UpgradeNeed.Shop, UpgradeNeed.Bustle, UpgradeNeed.Power, UpgradeNeed.Water, UpgradeNeed.Sewage, UpgradeNeed.Trash];

    private Button _close = null!, _map = null!, _move = null!, _own = null!;
    private Control _deeds = null!;
    private int _id = -1;
    private Domain _domain;
    private int _language = -1;

    public event Action? Close;
    /// <summary>The player asked for the domain map of the building shown.</summary>
    public event Action<Domain>? OpenMap;
    /// <summary>The player asked for the map of the building shown alone.</summary>
    public event Action? OpenBuildingMap;
    /// <summary>The player chose how many coaches the terminal shown runs.</summary>
    public event Action<int, int>? SetCoaches;
    /// <summary>The same for the rush hours.</summary>
    public event Action<int, int>? SetRushCoaches;
    /// <summary>The player wants to carry the building shown somewhere else.</summary>
    public event Action<int>? Move;
    internal Vector2 ClosePoint => _close.GetGlobalRect().GetCenter();
    internal Vector2 BuildingMapPoint => _own.GetGlobalRect().GetCenter();
    internal Vector2 MovePoint => _move.GetGlobalRect().GetCenter();
    internal string PoliceTip => _chips[(int)Need.Police].TooltipText;
    internal bool ShopBadgeIsRed => _chips[(int)Need.Shop] is { Visible: true, IsBad: true };

    private enum Need { Power, Water, Sewage, Trash, Police, Fire, Clinic, School1, School2, University, Park, Shop }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Wide, 0);
        // the band runs from edge to edge, so the sides are left to what is inside
        var panel = Hud.Panel(0.85f);
        (panel.ContentMarginLeft, panel.ContentMarginRight, panel.ContentMarginTop, panel.ContentMarginBottom) = (0, 0, 8, 12);
        AddThemeStyleboxOverride("panel", panel);
        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 8);
        AddChild(col);

        VBoxContainer Inset(int gap)
        {
            var m = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
            m.AddThemeConstantOverride("margin_left", (int)Side);
            m.AddThemeConstantOverride("margin_right", (int)Side);
            col.AddChild(m);
            var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            box.AddThemeConstantOverride("separation", gap);
            m.AddChild(box);
            return box;
        }

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 9);
        Inset(0).AddChild(head);
        _icon = Hud.NewIcon(head, "zoneR", 28);
        _name = Hud.NewLabel(head, 18);
        head.AddChild(_skyline = new Skyline { CustomMinimumSize = new Vector2(26, 18), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Pass });
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _close = Hud.NewButton(head, "cross", null, 14);
        _close.Pressed += () => Close?.Invoke();

        var band = new PanelContainer { MouseFilter = MouseFilterEnum.Pass };
        band.AddThemeStyleboxOverride("panel", _bandBox);
        col.AddChild(_band = band);
        var news = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        news.AddThemeConstantOverride("separation", 0);
        band.AddChild(news);
        Label Line(int size, Color? color = null)
        {
            var l = Hud.NewLabel(news, size, color);
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.CustomMinimumSize = new Vector2(Wide - Side * 2, 0);
            // before it is laid out it would wrap at every letter
            l.Size = new Vector2(Wide - Side * 2, 0);
            return l;
        }
        _say = Line(17);
        _todo = Line(14, new Color(0.89f, 0.91f, 0.94f));

        var body = Inset(4);
        VBoxContainer Group()
        {
            var rule = new ColorRect { Color = new Color(1, 1, 1, 0.09f), CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore };
            var rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            rows.AddThemeConstantOverride("separation", 3);
            body.AddChild(rule);
            body.AddChild(rows);
            _groups.Add((rule, rows));
            return rows;
        }

        var derelict = Group();
        _closed = new FactRow(derelict, "row.closed", meter: false);
        foreach (var why in new[] { ExitReason.Attendance, ExitReason.Commute, ExitReason.Freight, ExitReason.Customers }) _trends[why] = new FactRow(derelict, "trend." + why, meter: false);
        _noPower = new FactRow(derelict, "trend.power", meter: false);
        _noWater = new FactRow(derelict, "trend.water", meter: false);
        _mended = new FactRow(derelict, "row.mended");

        var living = Group();
        _residents = new FactRow(living, "row.residents");
        _happiness = new FactRow(living, "row.happiness");
        _outings = new FactRow(living, "row.outings");
        _schooled = new SplitRow(living, "row.schooled", SplitRow.Schools);
        var away = Group();
        _homeCommute = new FactRow(away, "row.commute");
        _homeWays = new SplitRow(away, "row.homeWays", SplitRow.Ways);

        var trade = Group();
        _customers = new FactRow(trade, "row.customers");
        _outsiders = new FactRow(trade, "row.outsiders", meter: false);
        _customerWays = new SplitRow(trade, "row.customerWays", SplitRow.Ways);
        _stock = new FactRow(trade, "row.stock");
        _suppliers = new SplitRow(trade, "row.suppliers", SplitRow.Suppliers);
        _empty = new FactRow(trade, "row.empty", meter: false);

        var goods = Group();
        _freight = new FactRow(goods, "row.freight");
        _waiting = new FactRow(goods, "row.waiting");
        _fleet = new FactRow(goods, "row.fleet");
        _served = new FactRow(goods, "row.served", meter: false);
        _exports = new FactRow(goods, "row.exports", meter: false);

        var work = Group();
        _staff = new FactRow(work, "row.staff");
        _short = new FactRow(work, "row.short", meter: false);
        _attendance = new FactRow(work, "row.attendance");
        _staffCommute = new FactRow(work, "row.staffCommute");
        _staffWays = new SplitRow(work, "row.staffWays", SplitRow.Ways);
        _staffFrom = new SplitRow(work, "row.staffFrom", SplitRow.Origins);

        var spaces = Group();
        _spaces = new FactRow(spaces, "row.spaces");
        _spacesPeak = new FactRow(spaces, "row.spacesPeak");
        _spacesStopped = new FactRow(spaces, "row.spacesStopped", meter: false);
        _spacesRode = new FactRow(spaces, "row.spacesRode", meter: false);
        _spacesBalance = new FactRow(spaces, "row.spacesBalance", meter: false);
        _spacesNear = new FactRow(spaces, "row.spacesNear", meter: false);
        _spacesMissed = new FactRow(spaces, "row.spacesMissed", meter: false);
        _spacesHomes = new FactRow(spaces, "row.spacesHomes", meter: false);
        _homeCars = new FactRow(spaces, "row.homeCars");
        _service = new FactRow(spaces, "row.service", meter: false);

        var point = Group();
        _pointLoads = new FactRow(point, "row.pointLoads");
        _pointGarbage = new FactRow(point, "row.pointGarbage");
        _pointServes = new FactRow(point, "row.pointServes", meter: false);

        var coaches = Group();
        _coaches = new SliderRow(coaches, "row.coaches", BusNetwork.MinBuses, BusNetwork.MaxBuses);
        _coaches.Changed += count => SetCoaches?.Invoke(_id, count);
        _coachesRush = new SliderRow(coaches, "row.coachesRush", BusNetwork.MinBuses, BusNetwork.MaxBuses);
        _coachesRush.Changed += count => SetRushCoaches?.Invoke(_id, count);
        _coachRiders = new FactRow(coaches, "row.coachRiders", meter: false);
        _coachOutside = new FactRow(coaches, "row.coachOutside", meter: false);
        _coachHere = new FactRow(coaches, "row.coachHere", meter: false);
        _coachBalance = new FactRow(coaches, "row.coachBalance", meter: false);

        var civic = Group();
        _use = new FactRow(civic, "row.use");
        _queue = new FactRow(civic, "row.queue", meter: false);
        _outOfReach = new FactRow(civic, "row.outOfReach", meter: false);
        _guests = new FactRow(civic, "row.parkNow");
        _towers = new FactRow(civic, "row.towers", meter: false);
        _fairOn = new FactRow(civic, "row.fairOn");
        _fairIn = new FactRow(civic, "row.fairIn", meter: false);
        _fairMissed = new FactRow(civic, "row.fairMissed", meter: false);
        _fairTakings = new FactRow(civic, "row.fairTakings", meter: false);
        _fairMinutes = new FactRow(civic, "row.fairMinutes", meter: false);
        _fairNext = new FactRow(civic, "row.fairNext", meter: false);
        _nightNow = new FactRow(civic, "row.nightNow", meter: false);
        _nightLast = new FactRow(civic, "row.nightLast");
        _nightWays = new SplitRow(civic, "row.nightWays", SplitRow.Ways);
        _nightMissed = new FactRow(civic, "row.nightMissed", meter: false);
        _loadsIn = new FactRow(civic, "row.loadsIn", meter: false);
        _loadsLate = new FactRow(civic, "row.loadsLate", meter: false);
        _marketTakings = new FactRow(civic, "row.marketTakings", meter: false);
        _railPlaces = new FactRow(civic, "row.railPlaces");
        _railOut = new FactRow(civic, "row.railOut", meter: false);
        _railIn = new FactRow(civic, "row.railIn", meter: false);
        _flown = new FactRow(civic, "row.flown");
        _flownWays = new SplitRow(civic, "row.flownWays", SplitRow.Ways);
        _portTakings = new FactRow(civic, "row.portTakings", meter: false);
        _graduates = new FactRow(civic, "row.graduates", meter: false);
        _upkeep = new FactRow(civic, "row.upkeep", meter: false);

        var third = Group();
        _bustle = new FactRow(third, "row.bustle");
        _either = Hud.NewLabel(third, 13, FactRow.Soft);
        _either.HorizontalAlignment = HorizontalAlignment.Center;
        _glad = new FactRow(third, "row.glad");

        var last = Group();
        var chips = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        chips.AddThemeConstantOverride("h_separation", 6);
        chips.AddThemeConstantOverride("v_separation", 5);
        last.AddChild(_services = chips);
        var icons = new[] { "power", "water", "sewage", "garbage", "police", "fire", "clinic", "school1", "school2", "university", "parkS", "zoneC" };
        var tints = new[] { Palette.Power, Palette.Water, Palette.Sewage, Palette.Garbage, new Color(0.55f, 0.72f, 1f), new Color(1f, 0.55f, 0.3f), new Color(0.4f, 0.85f, 0.75f), Learn, Learn, Learn, Leaf, Palette.ZoneC };
        for (var i = 0; i < _chips.Length; i++) chips.AddChild(_chips[i] = new Chip(icons[i], tints[i]));
        _grow = new FactRow(last, "row.grow", meter: false);
        _campus = new FactRow(last, "row.campus", meter: false);
        _tax = new FactRow(last, "row.tax", meter: false);

        var deeds = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        deeds.AddThemeConstantOverride("separation", 8);
        Inset(0).AddChild(_deeds = deeds);
        var box = new StyleBoxFlat { BgColor = new Color(0.3f, 0.6f, 1f, 0.3f), CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7, ContentMarginLeft = 10, ContentMarginRight = 10 };
        var over = (StyleBoxFlat)box.Duplicate();
        over.BgColor = new Color(0.3f, 0.6f, 1f, 0.55f);
        Button Deed(string icon, Action pressed)
        {
            var b = new Button { FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(40, 34), Icon = Icons.Texture(icon, 40, Colors.White) };
            b.AddThemeFontSizeOverride("font_size", 15);
            b.AddThemeConstantOverride("icon_max_width", 20);
            foreach (var (state, style) in new[] { ("normal", box), ("hover", over), ("pressed", over) }) b.AddThemeStyleboxOverride(state, style);
            b.Pressed += pressed;
            deeds.AddChild(TouchMode.Fit(b));
            return b;
        }
        _own = Deed("pin", () => OpenBuildingMap?.Invoke());
        _map = Deed("zoneI", () => OpenMap?.Invoke(_domain));
        _own.SizeFlagsHorizontal = _map.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _move = Deed("move", () => Move?.Invoke(_id));
        _move.IconAlignment = HorizontalAlignment.Center;
    }

    /// <summary>The most pressing thing about the building, what it is and then what to do about it; null when there is nothing to say.</summary>
    private static (string text, Color tone)? Advice(HudData.BuildingInfo s)
    {
        static (string, Color) Say(string key, Color tone, string about = "") => (string.Format(L10n.T("hint." + key), about), tone);
        if (s.Kind != BuildingKind.Zoned)
        {
            if (s.Coaches is { Trouble: not CoachTrouble.None and var trouble }) return Say("coach." + trouble, Urgent);
            if (s.Point is { } point)
                return s.NoDoor ? Say("point.NoDoor", Urgent) : !s.Powered ? Say("point.NoPower", Urgent)
                    : point.Loads >= ServiceSpecs.DailyLoads || point.Garbage >= ServiceSpecs.GarbageRoom ? Say("point.full", Soon) : null;
            if (UtilitySpecs.StopsWithout(s.Kind) && !(s.Powered && s.Watered)) return Say(s.Powered ? "water" : "power", Urgent);
            if (Specs.IsCarPark(s.Kind))
                return s.NoDoor ? Say("parking.NoDoor", Urgent) : !s.NeedsParking ? Say("parking.tomorrow", Plain)
                    : s.Parking is { Spaces: > 0 } lot && lot.PeakYesterday >= lot.Spaces ? Say("parking.full", Soon) : null;
            if (s.Parking is { MissedYesterday: > 0 }) return Say("spaces", Soon);
            if (s.Fair is { } fair) return !(fair.Minutes < ShopSpecs.MaxTripMinutes) ? Say("fair.far", Urgent) : null;
            if (s.Wholesale is { } hall && IsLate(hall.InTime, hall.Late)) return Say("market.late", Soon);
            if (s.Use < 0 || s.Landmark is not null || s.Rail is not null || s.Flights is not null) return null;
            if (s.TurnedAway > 0) return Say("park.full", Soon, s.TurnedAway.ToString("#,0"));
            var name = L10n.T(s.Kind.ToString());
            // a school never holds more than its seats: that it is too small shows in who waits
            return s.Use > 1 || s.Use > 0.95f && s.School is { Waiting: > 0 } ? Say("over", Urgent, name) : s.Use > 0.8f ? Say("near", s.Use > 0.95f ? Urgent : Soon, name)
                // the lorries of a new dump have yet to go round
                : s.Kind == BuildingKind.GarbageDump && !s.HasFullDay ? null : Say("enough", Calm, name);
        }
        if (s.Abandoned) return Say("abandoned", Plain);
        // whether it is supplied shows at once, whatever last night made of it
        if (!s.Powered) return Say("power", Urgent);
        if (!s.Watered) return Say("water", Urgent);
        // they want to leave: what for, and what would keep them
        var noSpace = s.Parking?.MissedYesterday ?? 0;
        if (s.Exit is not (ExitReason.None or ExitReason.Utilities))
        {
            var cure = s.Exit switch
            {
                ExitReason.Attendance => noSpace > 0 ? "spaces" : "staff", ExitReason.Freight => "freight", ExitReason.Commute => "commute", _ => null,
            };
            // what is missing has to be named as well: the first line only says that the goods stayed
            var advice = s.Exit == ExitReason.Freight && s.Unshipped ? L10n.T("hint.unshipped") : cure is null ? "" : Split(L10n.T("hint." + cure)).todo;
            return ($"{string.Format(L10n.T("exit.lastNight"), L10n.T("exit." + s.Exit))}：{advice}", Urgent);
        }
        // what a mall lacks is goods; the garbage of the others waits a while
        if (s.Service is ServiceTrouble.NoPoint or ServiceTrouble.NoPower || s.Mall && s.Service == ServiceTrouble.Full) return Say("service." + s.Service, Urgent);
        if (!s.Sewered) return Say("sewage", Urgent);
        if (s.TrashPile) return Say("trash", Urgent);
        var home = s.Zone == ZoneType.Residential;
        if (home && s.Commute > MoveOut.HomeCommuteMinutes) return Say("commute", Urgent);
        if (!home && s.Occupants > 0 && s.Attendance is >= 0 and < 0.5f) return noSpace > 0 ? Say("spaces", Urgent) : Say("staff", Urgent);
        if (s.Industry != IndustryKind.None && IndustrySpecs.RunsLorries(s.Industry) && SimWorld.FreightScoreOf(s.FreightRatio) < SimWorld.JammedFreight) return Say(s.Unshipped ? "unshipped" : "freight", Urgent);
        if (s.NeedsServices)
        {
            if (s.Police <= 0) return Say("service", Urgent, L10n.T(nameof(BuildingKind.PoliceStation)));
            if (s.Fire <= 0) return Say("service", Urgent, L10n.T(nameof(BuildingKind.FireStation)));
            if (home && s.Clinic <= 0) return Say("service", Urgent, L10n.T(nameof(BuildingKind.Clinic)));
        }
        if (home && s.NeedsServices && s.Leisure < 0.8f) return Say("stayin", s.Leisure < 0.5f ? Urgent : Soon);
        if (noSpace > 0) return Say("spaces", Soon);
        if (s.NobodyCanTake > 0) return Say("spaces.hire", Soon);
        if (s.Mall && s.LeftEmpty > 0 && s.LeftEmpty * 5 >= s.Served)
            return s.StockTrouble switch
            {
                StockTrouble.CutOff => (L10n.T("tip.unstocked.cut"), Urgent),
                StockTrouble.Jammed => (L10n.T("tip.unstocked.road"), Urgent),
                StockTrouble.FarAway => (L10n.T("tip.unstocked.park"), Urgent),
                _ => (L10n.T("tip.unstocked.fast"), Soon),
            };
        if (s.DaysToShrink > 0) return Say(s.Level > 1 ? "quiet" : "quiet.last", Urgent, s.DaysToShrink.ToString());
        if (s.Mall && s.CustomerRate >= CommerceSpecs.FullRate) return Say("crowded", Calm);
        if (s.Needs == UpgradeNeed.Shop) return Say("shop", Soon);
        // people take a while to move in
        if (s.HasFullDay && s.Occupants < s.Capacity * 0.5f) return Say("empty", Soon);
        if (s.Needs == UpgradeNeed.None) return s.GoodDaysToGo < 0 ? Say("fine", Calm) : s.GoodDaysToGo == 0 ? Say("grow.soon", Calm) : Say("grow.days", Calm, s.GoodDaysToGo.ToString());
        return Say("grow", Soon, StillMissing(s));
    }

    private static string StillMissing(HudData.BuildingInfo s)
    {
        var missing = new System.Collections.Generic.List<string>();
        foreach (var need in Missing)
            if ((s.Needs & need) != 0) missing.Add(L10n.T("grow." + need + (need == UpgradeNeed.Bustle && s.GladNeeded <= 1 ? ".home" : "")));
        return string.Join(L10n.T("hint.and"), missing);
    }


    /// <summary>What is the matter, and what to do about it: the two halves of a line of advice.</summary>
    private static (string what, string todo) Split(string line)
    {
        foreach (var mark in new[] { "：", ": ", "，" })
            if (line.IndexOf(mark, StringComparison.Ordinal) is var at and > 0)
            {
                var rest = line[(at + mark.Length)..];
                return (line[..at], rest.Length > 0 ? char.ToUpper(rest[0]) + rest[1..] : "");
            }
        return (line, "");
    }

    /// <summary>The colour of a share against the line below which it is bad: red under it, green from well above.</summary>
    private static Color Against(float share, float limit) => Domains.Grade(Mathf.Clamp(0.5f + (share - limit) / (1 - limit), 0, 1)).Lightened(0.1f);

    private static string Percent(float share) => $"{share * 100:0}%";

    public void Show(HudData.BuildingInfo s)
    {
        var zoned = s.Kind == BuildingKind.Zoned;
        var firm = s.Industry != IndustryKind.None;
        var home = zoned && s.Zone == ZoneType.Residential;
        var alive = zoned && !s.Abandoned;
        Head(s, zoned, firm, home);

        var advice = Advice(s);
        _band.Visible = advice is not null;
        if (advice is var (line, tone))
        {
            var (what, todo) = Split(line);
            _say.Text = what;
            _say.AddThemeColorOverride("font_color", tone);
            _todo.Text = todo;
            _todo.Visible = todo != "";
            _bandBox.BgColor = tone with { A = 0.17f };
        }

        foreach (var (_, rows) in _groups)
            foreach (var row in rows.GetChildren()) ((Control)row).Visible = false;
        if (zoned && s.Abandoned)
        {
            if (s.Exit != ExitReason.None) _closed.Show(L10n.T("closed." + s.Exit), Urgent);
            Trend(s);
            _mended.Show(s.MendedDays.ToString(), s.MendedDays / (float)MoveOut.DaysToReturn, Palette.Good, cells: MoveOut.DaysToReturn, of: $" / {string.Format(L10n.T("days.n"), MoveOut.DaysToReturn)}");
        }
        if (alive && home) Home(s);
        if (alive && s.Mall) Trade(s);
        if (alive && firm && IndustrySpecs.RunsLorries(s.Industry)) Goods(s);
        if (alive && !home) Work(s, firm);
        if (!zoned) Civic(s);
        if (s.Parking is { } parking) Spaces(s, parking);
        if (s.Service is { } trouble) Service(s, trouble);
        if (zoned)
        {
            _services.Visible = true;
            Services(s, home);
            // only the third level asks for it
            if (alive && s is { Level: 2, BustleNeeded: > 0 })
            {
                _bustle.Show(s.Bustle.ToString("#,0"), s.Bustle / (float)s.BustleNeeded, Domains.BustleTone(s.Bustle, s.BustleNeeded), of: $" / {s.BustleNeeded:#,0}");
                // in an apartment building happy people make up for it
                if (GladDecides(s))
                {
                    (_either.Text, _either.Visible) = (L10n.T("row.either"), true);
                    _glad.Show(Hud.MoodPercent(s.Happiness).ToString(), s.Happiness, Domains.GladTone(s.Happiness), s.GladNeeded, of: $" / {s.GladNeeded * 100:0}%");
                }
            }
            if (alive && s.Needs != UpgradeNeed.None && advice?.text != L10nGrow(s)) _grow.Show(StillMissing(s));
            if (s.Campus) _campus.Show($"+{(TaxRules.CampusTax - 1) * 100:0}%", Gold);
            // while people hold the road nothing is paid
            if (alive && s.InProtest) _tax.Show("0", Urgent, " " + L10n.T("card.protest"));
            else if (alive && s.HasYesterday) _tax.Show("+" + s.Tax.ToString("#,0"), Palette.Good.Lightened(0.25f));
        }

        var before = false;
        foreach (var (rule, rows) in _groups)
        {
            var any = false;
            foreach (var row in rows.GetChildren()) any |= ((Control)row).Visible;
            rows.Visible = any;
            rule.Visible = any && before;
            before |= any;
        }
    }

    /// <summary>How what drove everybody out grew worse from one day to the next.</summary>
    private void Trend(HudData.BuildingInfo s)
    {
        if (s.Past.Length == 0) return;
        if (_trends.TryGetValue(s.Exit, out var row))
        {
            Func<PastDay, string> figure = s.Exit switch
            {
                ExitReason.Attendance => d => $"{d.Attendance * 100:0}",
                ExitReason.Commute => d => $"{d.Commute:0}",
                ExitReason.Freight => d => d.FreightRatio.ToString("0.0"),
                _ => d => d.Trips.Served.ToString("#,0"),
            };
            var unit = s.Exit switch { ExitReason.Attendance => "%", ExitReason.Commute => " " + L10n.T("minutes"), ExitReason.Freight => L10n.T("times"), _ => "" };
            row.Show(string.Join("→", Array.ConvertAll(s.Past, d => figure(d))) + unit);
        }
        Cut(_noPower, d => !d.Powered);
        Cut(_noWater, d => !d.Watered);

        void Cut(FactRow without, Predicate<PastDay> dry)
        {
            var days = Array.ConvertAll(Array.FindAll(s.Past, dry), d => d.Day + 1);
            if (days.Length > 0) without.Show(string.Format(L10n.T("past.day.n"), days.Length == 1 ? days[0].ToString() : days[^1] - days[0] == days.Length - 1 ? $"{days[0]}–{days[^1]}" : string.Join(", ", days)), Urgent);
        }
    }

    private static string L10nGrow(HudData.BuildingInfo s) => string.Format(L10n.T("hint.grow"), StillMissing(s));

    private void Head(HudData.BuildingInfo s, bool zoned, bool firm, bool home)
    {
        _id = s.Id;
        var (icon, tint) = s.Kind switch
        {
            BuildingKind.PowerPlant => ("power", Palette.Power),
            BuildingKind.WaterPump => ("water", Palette.Water),
            BuildingKind.SewagePlant => ("sewage", Palette.Sewage),
            BuildingKind.GarbageDump => ("garbage", Palette.Garbage),
            BuildingKind.BusDepot => ("bus", Palette.Bus),
            BuildingKind.CoachTerminal => ("bus", Palette.Coach.Lightened(0.45f)),
            BuildingKind.CarPark or BuildingKind.ParkingGarage => ("parking", Palette.Parking),
            BuildingKind.ServicePoint => ("servicepoint", Palette.Parking),
            BuildingKind.MetroStation or BuildingKind.MetroPortal => ("metro", Metro),
            BuildingKind.ElementarySchool => ("school1", Learn),
            BuildingKind.HighSchool => ("school2", Learn),
            BuildingKind.University => ("university", Learn),
            BuildingKind.SmallPark => ("parkS", Leaf),
            BuildingKind.LargePark => ("parkL", Leaf),
            BuildingKind.Playground => ("parkS", Leaf),
            BuildingKind.SportsPark or BuildingKind.AmusementPark => ("parkL", Leaf),
            BuildingKind.CentralPark => ("parkL", Gold),
            BuildingKind.ConventionCenter or BuildingKind.NightMarket or BuildingKind.WholesaleMarket or BuildingKind.FreightStation or BuildingKind.Airport => ("signature", Gold),
            BuildingKind.PoliceStation => ("police", new Color(0.55f, 0.72f, 1f)),
            BuildingKind.FireStation => ("fire", new Color(1f, 0.55f, 0.3f)),
            BuildingKind.Clinic => ("clinic", new Color(0.4f, 0.85f, 0.75f)),
            _ => s.Zone switch { ZoneType.Residential => ("zoneR", Palette.ZoneR), ZoneType.Commercial => ("zoneC", Palette.ZoneC), _ => ("zoneI", Palette.Industry(s.Industry)) },
        };
        if (s.Abandoned) (icon, tint) = ("abandoned", new Color(0.62f, 0.62f, 0.65f));
        _icon.Texture = Icons.Texture(icon, 60, tint);
        _name.Text = L10n.T(!zoned ? s.Kind.ToString()
            : firm ? IndustryPanel.KeyOf(s.Industry)
            : (home ? "ZoneR" : "ZoneC") + (s.Low ? ".low" : ".high"));
        _skyline.Visible = zoned;
        _skyline.Set(s.Level);
        _skyline.TooltipText = string.Format(L10n.T("card.level"), s.Level);

        var domain = firm ? Domain.Industry : Domains.Of(s.Kind);
        // its fairs are not among the events of that map
        _map.Visible = domain != Domain.None && s.Kind != BuildingKind.ConventionCenter;
        _own.Visible = s.Views.Length > 0;
        _own.Disabled = s.Abandoned && s.Past.Length == 0;
        _own.Modulate = new Color(1, 1, 1, _own.Disabled ? 0.4f : 1);
        _own.TooltipText = L10n.T(_own.Disabled ? "card.building.none" : "card.building.d");
        _move.Visible = s.Kind is not (BuildingKind.Zoned or BuildingKind.MetroPortal);
        _deeds.GetParent<Control>().GetParent<Control>().Visible = _map.Visible || _move.Visible || _own.Visible;
        if (domain == _domain && _language == Settings.Language) return;
        (_domain, _language) = (domain, Settings.Language);
        _own.Text = " " + L10n.T("domain.Building");
        _move.TooltipText = L10n.Tip("card.move");
        _close.TooltipText = L10n.T("close");
        _band.TooltipText = L10n.T("card.band");
        if (domain == Domain.None) return;
        var (mapIcon, mapTint) = Domains.Look(domain);
        _map.Icon = Icons.Texture(mapIcon, 40, mapTint);
        _map.Text = " " + string.Format(L10n.T("card.openMap"), L10n.T("domain." + domain));
        _map.TooltipText = L10n.T("card.openMap.d");
    }

    private static Color Fullness(float full) => Palette.Bad.Lerp(Palette.Good, Mathf.Clamp(full * 1.4f, 0, 1));

    /// <summary>Whether this is an apartment building that happy people would lift to the last level.</summary>
    private static bool GladDecides(HudData.BuildingInfo s) =>
        s is { Zone: ZoneType.Residential, Kind: BuildingKind.Zoned, Abandoned: false, Level: 2, BustleNeeded: > 0, GladNeeded: <= 1, Happiness: >= 0 };

    private void Home(HudData.BuildingInfo s)
    {
        var full = s.Capacity > 0 ? s.Occupants / (float)s.Capacity : 0;
        _residents.Show(s.Occupants.ToString(), full, Fullness(full), of: $" / {s.Capacity}");
        // told further down where it decides about the last level
        if (s.Happiness >= 0 && !GladDecides(s))
        {
            var mood = Hud.MoodTone(s.Happiness);
            _happiness.Show($"{Hud.MoodPercent(s.Happiness)}%", s.Happiness, mood, Happiness.StartsBelow, tone: mood);
        }
        if (s.Occupants > 0 && s.HasFullDay)
        {
            var tone = Domains.Grade(MathF.Round(s.Leisure * 10) / 10).Lightened(0.15f);
            _outings.Show(Percent(s.OutShare), s.OutShare, tone, tone: tone);
        }
        _schooled.Show(s.Schooled);
        if (s.Commute > 0)
        {
            const float worst = MoveOut.HomeCommuteMinutes * 1.5f;
            var tone = s.Commute > MoveOut.HomeCommuteMinutes ? Urgent : s.Commute > 20 ? Palette.Power : Palette.Good;
            _homeCommute.Show($"{s.Commute:0} {L10n.T("minutes")}", s.Commute / worst, tone, MoveOut.HomeCommuteMinutes / worst, tone: tone);
        }
        _homeWays.Show(s.CameBy);
    }

    private void Trade(HudData.BuildingInfo s)
    {
        // a mall without a full day behind it has nothing to show yet
        if (s.Customers >= 0)
        {
            var most = s.CustomersNeeded * CommerceSpecs.FullRate;
            var tone = Domains.CustomerTone((s.Customers + s.Outsiders) / (float)s.CustomersNeeded);
            _customers.About = string.Format(L10n.T("row.customers.d"), s.CustomersNeeded, Mathf.CeilToInt(s.CustomersNeeded * CommerceSpecs.WeakRate));
            _customers.Show(s.Customers.ToString("#,0"), (s.Customers + s.Outsiders) / most, tone, CommerceSpecs.WeakRate / CommerceSpecs.FullRate, of: $" / {most:#,0}");
        }
        if (s.Outsiders > 0) _outsiders.Show("＋" + s.Outsiders.ToString("#,0"));
        _customerWays.Show(s.ArrivedBy);
        var fill = s.StockCap > 0 ? s.Stock / (float)s.StockCap : 0;
        _stock.Show(s.Stock.ToString(), fill, Domains.Grade(Mathf.Clamp(fill / CommerceSpecs.ReorderShare, 0, 1)), of: $" / {s.StockCap}", tone: s.Stock == 0 ? Urgent : null);
        if (s.HasLoads)
        {
            var outside = Mathf.RoundToInt(s.OutsideShare * 100);
            _suppliers.Show([100 - outside, outside], unit: null);
        }
        if (s.LeftEmpty > 0) _empty.Show(string.Format(L10n.T("people.n"), s.LeftEmpty.ToString("#,0")), Urgent);
    }

    private void Goods(HudData.BuildingInfo s)
    {
        var slow = Math.Max(1, s.FreightRatio);
        var tone = Domains.Grade(SimWorld.FreightScoreOf(s.FreightRatio)).Lightened(0.1f);
        if (s.FreightRatio >= 0) _freight.Show(slow < 1.15f ? L10n.T("freight.clear") : string.Format(L10n.T("freight.slow"), slow.ToString("0.0")), (slow - 1) / (Shared.FreightAwful - 1), tone, 1, tone: tone);
        if (s.Industry != IndustryKind.Logistics) return;
        _waiting.Show(s.Waiting.ToString(), s.WaitingCap > 0 ? s.Waiting / (float)s.WaitingCap : 0, s.Waiting >= s.WaitingCap ? Palette.Power : Palette.Good, of: $" / {string.Format(L10n.T("loads.n"), s.WaitingCap)}");
        _fleet.Show(s.LorriesBusy.ToString(), s.Lorries > 0 ? s.LorriesBusy / (float)s.Lorries : 0, Palette.Good, cells: s.Lorries, of: $" / {string.Format(L10n.T("lorries.out"), s.Lorries)}");
        _served.Show(string.Format(L10n.T("malls.n"), s.ServedMalls));
        if (s.HasYesterday) _exports.Show(string.Format(L10n.T("exports.n"), s.Exports.ToString("#,0"), (s.Exports * FirmSpecs.ExportPay).ToString("#,0")));
    }

    private void Work(HudData.BuildingInfo s, bool firm)
    {
        var full = s.Capacity > 0 ? s.Occupants / (float)s.Capacity : 0;
        _staff.Show(s.Occupants.ToString(), full, Fullness(full), of: $" / {s.Capacity}");
        if (s.Short > 0)
        {
            _short.About = string.Format(L10n.T("row.short.d"), L10n.T("schooled." + (int)s.Wanted));
            _short.Show("−" + s.Short.ToString("#,0"), Urgent, " " + L10n.T("schooled." + (int)s.Wanted));
        }
        if (s.Occupants > 0 && s.Attendance >= 0)
        {
            var limit = firm ? MoveOut.FirmAttendance : MoveOut.ShopAttendance;
            var tone = Against(s.Attendance, limit);
            _attendance.About = string.Format(L10n.T("row.attendance.d"), Percent(limit));
            _attendance.Show(Percent(s.Attendance), s.Attendance, tone, limit, tone: tone);
        }
        if (s.Commute > 0)
        {
            // the scale of the commute maps of shops and firms
            var tone = Domains.Grade((75 - s.Commute) / 45f).Lightened(0.1f);
            _staffCommute.Show($"{s.Commute:0} {L10n.T("minutes")}", s.Commute / 75f, tone, tone: tone);
        }
        _staffWays.Show(s.CameBy);
        _staffFrom.Show(s.StaffFrom);
    }

    /// <summary>The spaces at a car park, or those a building has of its own and near it.</summary>
    private void Spaces(HudData.BuildingInfo s, ParkingReport p)
    {
        var carPark = Specs.IsCarPark(s.Kind);
        if (carPark && !s.NeedsParking || p.Spaces == 0 && !s.OnWalkway) return;
        void Bar(FactRow row, int cars) => row.Show(cars.ToString(), cars / (float)p.Spaces, cars >= p.Spaces ? Palette.Power : Palette.Good, of: $" / {p.Spaces}");
        if (s is { OnWalkway: true, Zone: ZoneType.Residential, Kind: BuildingKind.Zoned })
        {
            if (s.Occupants > 0) _homeCars.Show(s.HomeCars.ToString(), s.HomeCars / (float)s.Occupants, Palette.Good, of: $" / {s.Occupants}");
            return;
        }
        if (p.Spaces > 0) Bar(_spaces, p.Taken);
        if (carPark)
        {
            if (s.HomeCars > 0) _spacesHomes.Show(string.Format(L10n.T("cars.n"), s.HomeCars.ToString("#,0")));
            if (!s.HasYesterday) return;
            Bar(_spacesPeak, p.PeakYesterday);
            _spacesStopped.Show(string.Format(L10n.T("cars.n"), p.StoppedYesterday.ToString("#,0")));
            if (s.HasRides) _spacesRode.Show(string.Format(L10n.T("cars.n"), p.RodeYesterday.ToString("#,0")));
            if (p.StoppedYesterday + s.HomeCars > 0) Balance(_spacesBalance, (p.StoppedYesterday + s.HomeCars) * Specs.ParkingFee - Specs.UtilityUpkeep(s.Kind));
            return;
        }
        _spacesNear.Show(s.SpacesNear is { } free ? string.Format(L10n.T("spaces.free"), free.ToString("#,0")) : L10n.T("spaces.none"));
        if (p.MissedYesterday > 0) _spacesMissed.Show(string.Format(L10n.T("people.n"), p.MissedYesterday.ToString("#,0")), Urgent);
    }

    /// <summary>What comes by handcart, and whether it can.</summary>
    private void Service(HudData.BuildingInfo s, ServiceTrouble trouble)
    {
        if (trouble == ServiceTrouble.Fine && s.Mall) _service.Show(string.Format(L10n.T("service.loads"), s.ServiceLoads), Palette.Good.Lightened(0.25f));
        else _service.Show(L10n.T("service." + trouble), trouble == ServiceTrouble.Fine ? Palette.Good.Lightened(0.25f) : Urgent);
    }

    private static void Balance(FactRow row, long of) => row.Show((of < 0 ? "−$" : "+$") + Math.Abs(of).ToString("#,0"), of < 0 ? Urgent : Palette.Good.Lightened(0.25f));

    private void Civic(HudData.BuildingInfo s)
    {
        if (s.Point is { } point)
        {
            void Bar(FactRow row, int of, int most) => row.Show(of.ToString("#,0"), of / (float)most, of >= most ? Palette.Power : Palette.Good, of: $" / {most:#,0}");
            Bar(_pointLoads, point.Loads, ServiceSpecs.DailyLoads);
            Bar(_pointGarbage, point.Garbage, ServiceSpecs.GarbageRoom);
            _pointServes.Show(string.Format(L10n.T("buildings.n"), point.Serves));
            return;
        }
        if (s.Coaches is { } c)
        {
            string People(int n) => string.Format(L10n.T("people.n"), n.ToString("#,0"));
            _coaches.Show(c.Coaches, string.Format(L10n.T("line.count.bus"), c.Coaches));
            _coachesRush.Show(c.RushCoaches, string.Format(L10n.T("line.count.bus"), c.RushCoaches));
            if (s.HasYesterday) _coachRiders.Show(People(c.RidersYesterday));
            _coachOutside.Show(People(c.WaitingOutside));
            _coachHere.Show(People(c.WaitingHere));
            // the terminal's own upkeep is in it
            if (c.Balance is { } balance) Balance(_coachBalance, balance);
            return;
        }
        string Count(int n) => string.Format(L10n.T("people.n"), n.ToString("#,0"));
        if (s.Landmark is { } park)
        {
            _guests.Show(park.Now.ToString("#,0"), park.Now / (float)park.Room, Palette.Good, of: $" / {park.Room:#,0}");
            _towers.Show(string.Format(L10n.T("buildings.n"), park.Towers));
        }
        else if (s.Fair is { } fair)
        {
            if (fair.On is { } on) _fairOn.Show(on.In.ToString("#,0"), on.Of > 0 ? on.In / (float)on.Of : 0, Palette.Good, of: $" / {on.Of:#,0}");
            if (fair.Last is { } last)
            {
                _fairIn.Show(Count(last.Admitted));
                _fairMissed.Show(Count(last.Missed), last.Missed * 10 > last.Planned ? Urgent : null);
                _fairTakings.Show("+" + last.Income.ToString("#,0"), Palette.Good.Lightened(0.25f));
            }
            _fairMinutes.Show(float.IsFinite(fair.Minutes) ? $"{fair.Minutes:0} {L10n.T("minutes")}" : "—");
            _fairNext.Show($"{L10n.Date(fair.Next)} {L10n.Weekday(fair.Next)}");
        }
        else if (s.Night is { } night)
        {
            if (night.Open) _nightNow.Show(Count(night.Now));
            if (s.HasYesterday)
            {
                _nightLast.Show(night.Last.ToString("#,0"), night.Last / (float)MarketSpecs.NightGuests, Palette.Good, of: $" / {MarketSpecs.NightGuests:#,0}");
                if (night.Last > 0) _nightWays.Show(night.Ways);
                if (night.Missed > 0) _nightMissed.Show(Count(night.Missed), night.Missed * 10 > night.Last ? Urgent : null);
                _marketTakings.Show("+" + ((long)night.Last * MarketSpecs.PerGuest).ToString("#,0"), Palette.Good.Lightened(0.25f));
            }
        }
        else if (s.Wholesale is { } hall)
        {
            if (hall.InTime + hall.Late > 0)
            {
                _loadsIn.Show(string.Format(L10n.T("loads.n"), hall.InTime.ToString("#,0")));
                _loadsLate.Show(string.Format(L10n.T("loads.n"), hall.Late.ToString("#,0")), IsLate(hall.InTime, hall.Late) ? Urgent : null);
                _marketTakings.Show("+" + hall.Income.ToString("#,0"), Palette.Good.Lightened(0.25f));
            }
        }
        else if (s.Rail is { } rail)
        {
            _railPlaces.Show(rail.Taken.ToString("#,0"), rail.Taken / (float)PortSpecs.Lorries, rail.Taken >= PortSpecs.Lorries ? Palette.Power : Palette.Good, of: $" / {PortSpecs.Lorries}");
            if (s.HasYesterday)
            {
                _railOut.Show(string.Format(L10n.T("loads.n"), rail.Out.ToString("#,0")));
                _railIn.Show(string.Format(L10n.T("loads.n"), rail.In.ToString("#,0")));
                _portTakings.Show("+" + rail.Income.ToString("#,0"), Palette.Good.Lightened(0.25f));
            }
        }
        else if (s.Flights is { } flights)
        {
            if (s.HasYesterday)
            {
                _flown.Show(flights.Landed.ToString("#,0"), flights.Landed / (float)PortSpecs.Seats, Palette.Good, of: $" / {PortSpecs.Seats:#,0}");
                if (flights.Landed > 0) _flownWays.Show(flights.Ways);
                _portTakings.Show("+" + flights.Income.ToString("#,0"), Palette.Good.Lightened(0.25f));
            }
        }
        else if (s.Use >= 0)
        {
            // a plant running near its limit is a warning; a full school is a good thing, and one with people waiting for a seat no alarm
            var color = s.School is { } seats ? seats.Waiting > 0 ? Palette.Power : Palette.Good
                : s.Use > 0.95f ? Palette.Bad : s.Use > 0.8f ? Palette.Power : Palette.Good;
            if (s.School is { } pupils) _use.Show(pupils.Studying.ToString("#,0"), s.Use, color, of: $" / {pupils.Seats:#,0}");
            else _use.Show(Percent(Mathf.Min(s.Use, 9.99f)), s.Use, color);
        }
        if (s.School is { } stage)
        {
            string People(int n) => string.Format(L10n.T("people.n"), n.ToString("#,0"));
            _queue.Show(People(stage.Waiting));
            _outOfReach.Show(People(stage.OutOfReach), stage.OutOfReach > 0 ? Urgent : null);
            _graduates.Show(People(stage.GraduatingTomorrow));
        }
        _upkeep.Show("−" + s.Upkeep.ToString("#,0"));
    }

    /// <summary>Whether so many loads of a night came too late that something should be done about it.</summary>
    private static bool IsLate(int inTime, int late) => late * 5 > inTime + late;

    private void Services(HudData.BuildingInfo s, bool home)
    {
        _chips[(int)Need.Power].Set(s.Powered ? Chip.State.Ok : Chip.State.Bad);
        _chips[(int)Need.Water].Set(s.Watered ? Chip.State.Ok : Chip.State.Bad);
        _chips[(int)Need.Sewage].Set(s.Sewered ? Chip.State.Ok : Chip.State.Bad);
        _chips[(int)Need.Trash].Set(s.TrashPile ? Chip.State.Bad : Chip.State.Ok);
        // a missing service is a fault only once the city is big enough to need it
        Chip.State Service(float cover) => cover > 0.5f ? Chip.State.Ok : cover > 0 ? Chip.State.Part : s.NeedsServices ? Chip.State.Bad : Chip.State.Off;
        var why = s.NeedsServices && s.Unschooled > 0 ? string.Format(L10n.T("need.unschooled"), s.Unschooled.ToString("#,0")) : "";
        _chips[(int)Need.Police].Set(true, Service(s.Police), why);
        _chips[(int)Need.Fire].Set(true, Service(s.Fire), why);
        // where people without schooling are, somebody may be taken ill as well
        _chips[(int)Need.Clinic].Set(home || why.Length > 0, Service(s.Clinic), why);
        _chips[(int)Need.School1].Set(home, s.Elementary > 0.5f ? Chip.State.Ok : s.Elementary > 0 ? Chip.State.Part : Chip.State.Off);
        _chips[(int)Need.School2].Set(home, s.HighSchool > 0.5f ? Chip.State.Ok : s.HighSchool > 0 ? Chip.State.Part : Chip.State.Off);
        _chips[(int)Need.University].Set(home, s.University > 0.5f ? Chip.State.Ok : s.University > 0 ? Chip.State.Part : Chip.State.Off);
        _chips[(int)Need.Park].Set(s.Zone != ZoneType.Industrial, s.Park > 0 ? Chip.State.Ok : Chip.State.Off);
        _chips[(int)Need.Shop].Set(home, s.ShopNear ? Chip.State.Ok : Chip.State.Bad);
    }

    /// <summary>Three bars, each taller than the last; as many are lit as the building has levels.</summary>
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
            for (var i = 0; i < 3; i++)
            {
                var tall = 6 + i * 5;
                DrawRect(new Rect2(i * 9, Size.Y - tall - 1, 7, tall), i < _level ? new Color(0.87f, 0.91f, 0.96f) : new Color(1, 1, 1, 0.18f));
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

        /// <param name="why">What makes it matter more here, on a line of its own.</param>
        public void Set(bool shown, State s, string why = "")
        {
            Visible = shown;
            TooltipText = $"{L10n.T("need." + _name)}：{L10n.T("state." + s)}\n{L10n.T("need." + _name + ".d")}{(why.Length > 0 ? "\n" + why : "")}";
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
            DrawTextureRect(Icons.Texture(_name, 40, new Color(ink.R, ink.G, ink.B)), new Rect2(mid - new Vector2(9, 9), new Vector2(18, 18)), false, new Color(1, 1, 1, ink.A));
        }
    }
}
