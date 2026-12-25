using System;
using System.Text;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The tray of events: what can be held and how large, then where (a click on the map) and on which day;
/// below it the one under way, those booked and what the last ones brought.
/// </summary>
public partial class EventPanel : VBoxContainer
{
    public static readonly Color Tint = new(1f, 0.78f, 0.32f);
    private static readonly Color Soft = new(0.8f, 0.85f, 0.92f);
    private static readonly EventKind[] Kinds = [EventKind.Election, EventKind.Sports, EventKind.Concert];
    private static readonly EventSize[] Sizes = [EventSize.Small, EventSize.Medium, EventSize.Large];
    public const int Days = EventSpecs.BookToDays - EventSpecs.BookFromDays + 1;

    private sealed class Row
    {
        public Control Line = null!;
        public Button Name = null!;
        public Button[] Sizes = [];
        public Label Fee = null!, People = null!, Boost = null!, Why = null!;
        public EventSize Size;
    }

    private readonly Row[] _rows = new Row[EventSpecs.Kinds];
    private readonly HBoxContainer _where, _days, _now;
    private readonly Label _venueName, _nowText;
    private readonly TextureRect _nowIcon;
    private readonly Button[] _dayButtons = new Button[Days];
    private readonly VBoxContainer _list;
    private readonly Action _picked, _dropped;
    private readonly Action<ISimCommand> _send;

    private EventKind? _kind;
    private int _venue = -1;
    private BuildingKind _venueKind;
    /// <summary>Why the last click on the map did not give a venue, to be read where its name would stand.</summary>
    private string? _venueNote;

    /// <summary>The building picked to hold the event at, -1 for none.</summary>
    public int Venue => _venue;
    /// <summary>The first day that can be booked, as the clock counts them.</summary>
    private int _firstDay;
    private string _listed = "";
    private int _language = -1;

    public static string Icon(EventKind k) => k switch { EventKind.Concert => "music", EventKind.Sports => "ball", _ => "vote" };

    /// <summary>The name of an event, with its size where it has one.</summary>
    public static string Name(EventKind k, EventSize s) =>
        k == EventKind.Election ? L10n.T("event." + k) : string.Format(L10n.T("event.sized"), L10n.T("event." + k), L10n.T("event.size." + s));

    /// <param name="picked">A kind of event is in hand: the next click on the map says where.</param>
    /// <param name="dropped">Nothing is in hand any more.</param>
    public EventPanel(Action picked, Action dropped, Action<ISimCommand> send)
    {
        (_picked, _dropped, _send) = (picked, dropped, send);
        AddThemeConstantOverride("separation", 8);
        var kinds = new ButtonGroup { AllowUnpress = true };
        foreach (var k in Kinds) _rows[(int)k] = NewRow(k, kinds);

        _where = new HBoxContainer { Visible = false };
        _where.AddThemeConstantOverride("separation", 8);
        AddChild(_where);
        Hud.NewIcon(_where, "pin", 20, Tint);
        _venueName = Hud.NewLabel(_where, 16);

        _days = new HBoxContainer { Visible = false };
        _days.AddThemeConstantOverride("separation", 3);
        AddChild(_days);
        for (var i = 0; i < Days; i++)
        {
            var offset = i;
            var b = _dayButtons[i] = Hud.NewTextButton(_days, 13);
            b.CustomMinimumSize = new Vector2(44, 46);
            b.Pressed += () => Book(_firstDay + offset);
        }

        AddChild(new HSeparator());
        _now = new HBoxContainer { Visible = false };
        _now.AddThemeConstantOverride("separation", 8);
        AddChild(_now);
        _nowIcon = Hud.NewIcon(_now, "music", 20, Tint);
        _nowText = Hud.NewLabel(_now, 16);
        _list = new VBoxContainer();
        _list.AddThemeConstantOverride("separation", 4);
        AddChild(_list);
    }

    private Row NewRow(EventKind k, ButtonGroup kinds)
    {
        var row = new Row();
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 8);
        AddChild(line);
        row.Line = line;

        row.Name = Hud.NewButton(line, Icon(k), Tint, 22, toggle: true);
        row.Name.ButtonGroup = kinds;
        row.Name.CustomMinimumSize = new Vector2(150, 40);
        row.Name.ExpandIcon = false;
        row.Name.IconAlignment = HorizontalAlignment.Left;
        row.Name.Alignment = HorizontalAlignment.Left;
        row.Name.AddThemeFontSizeOverride("font_size", 16);
        row.Name.AddThemeConstantOverride("icon_max_width", 22);
        row.Name.Pressed += () =>
        {
            if (row.Name.ButtonPressed) Pick(k, row.Size);
            else Drop(tell: true);
        };

        var sizes = new HBoxContainer { CustomMinimumSize = new Vector2(132, 0) };
        sizes.AddThemeConstantOverride("separation", 3);
        line.AddChild(sizes);
        if (k != EventKind.Election)
        {
            var group = new ButtonGroup();
            row.Sizes = new Button[Sizes.Length];
            foreach (var s in Sizes)
            {
                var b = row.Sizes[(int)s] = Hud.NewTextButton(sizes, 15, toggle: true);
                b.ButtonGroup = group;
                b.CustomMinimumSize = new Vector2(42, 40);
                b.ButtonPressed = s == EventSize.Small;
                b.Pressed += () => Pick(k, s);
            }
        }

        var fee = new HBoxContainer { CustomMinimumSize = new Vector2(104, 0) };
        fee.AddThemeConstantOverride("separation", 4);
        line.AddChild(fee);
        Hud.NewIcon(fee, "coin", 16, new Color(1f, 0.82f, 0.3f));
        row.Fee = Hud.NewLabel(fee, 15);
        var people = new HBoxContainer { CustomMinimumSize = new Vector2(88, 0) };
        people.AddThemeConstantOverride("separation", 4);
        line.AddChild(people);
        Hud.NewIcon(people, "people", 16, Soft);
        row.People = Hud.NewLabel(people, 15);
        var boost = new HBoxContainer { CustomMinimumSize = new Vector2(48, 0), MouseFilter = MouseFilterEnum.Pass };
        boost.AddThemeConstantOverride("separation", 4);
        line.AddChild(boost);
        if (k != EventKind.Election) Hud.NewIcon(boost, "zoneC", 16, Palette.ZoneC);
        row.Boost = Hud.NewLabel(boost, 15);
        row.Why = Hud.NewLabel(line, 14, Soft);
        return row;
    }

    private void Pick(EventKind k, EventSize s)
    {
        if (_kind != k) (_venue, _venueNote) = (-1, null);
        _kind = k;
        var row = _rows[(int)k];
        row.Size = s;
        // pressing a size picks its kind as well: the name of whichever kind was in hand lets go
        foreach (var other in _rows) other.Name.SetPressedNoSignal(other == row);
        if (row.Sizes.Length > 0) row.Sizes[(int)s].SetPressedNoSignal(true);
        _picked();
    }

    /// <summary>Lets go of whatever was about to be booked.</summary>
    public void Drop() => Drop(tell: false);

    private void Drop(bool tell)
    {
        if (_kind is null) return;
        _rows[(int)_kind.Value].Name.SetPressedNoSignal(false);
        _kind = null;
        (_venue, _venueNote) = (-1, null);
        if (tell) _dropped();
    }

    /// <summary>A building was clicked on the map while an event is in hand: it is the venue if it is of the right kind and on a road; if not, the tray says which it is.</summary>
    public void PickVenue(int building, BuildingKind kind, bool road)
    {
        if (_kind is not { } k || k == EventKind.Election) return;
        var wanted = EventSpecs.Venue(k);
        if (kind == wanted && road) (_venue, _venueKind, _venueNote) = (building, kind, null);
        else (_venue, _venueNote) = (-1, kind == wanted ? L10n.T("event.refuse.NoVenue") : string.Format(L10n.T("event.needs"), L10n.T(wanted.ToString())));
    }

    private void Book(int day)
    {
        if (_kind is not { } k) return;
        _send(new BookEvent(k, _rows[(int)k].Size, _venue, day));
        Drop(tell: true);
    }

    private (EventKind Kind, EventSize Size, int Venue)? Wanted =>
        _kind is { } k && (k == EventKind.Election || _venue >= 0) ? (k, _rows[(int)k].Size, k == EventKind.Election ? -1 : _venue) : null;

    public void Show(HudData d)
    {
        var relabel = _language != Settings.Language;
        _language = Settings.Language;
        foreach (var k in Kinds)
        {
            var row = _rows[(int)k];
            var can = d.EventVenue[(int)k];
            if (!can && _kind == k) Drop(tell: true);
            row.Name.Disabled = !can;
            row.Line.Modulate = new Color(1, 1, 1, can ? 1 : 0.45f);
            foreach (var b in row.Sizes) b.Disabled = !can;
            row.Fee.Text = EventSpecs.Fee(k, row.Size).ToString("#,0");
            row.People.Text = k == EventKind.Election ? $"{EventSpecs.ElectionTurnout * 100:0}%" : EventSpecs.Audience(k, row.Size).ToString("#,0");
            row.Boost.Text = k == EventKind.Election ? "" : $"×{EventSpecs.ShopBoost(k, row.Size)}";
            row.Why.Text = can ? "" : d.EventVenueCutOff[(int)k] ? L10n.T("event.refuse.NoVenue") : string.Format(L10n.T("event.needs"), L10n.T(EventSpecs.Venue(k).ToString()));
            if (!relabel) continue;
            row.Name.Text = L10n.T("event." + k);
            row.Name.TooltipText = L10n.Tip("event." + k);
            row.Boost.GetParent<Control>().TooltipText = k == EventKind.Election ? "" : L10n.T("event.boost");
            foreach (var s in Sizes)
                if (row.Sizes.Length > 0) row.Sizes[(int)s].Text = L10n.T("event.size." + s);
        }

        // the answers on screen are for what was asked last time round: while they are for something else, no day can be pressed
        var wanted = Wanted;
        var fresh = wanted is not null && d.EventPick == wanted;
        if (fresh && _venue >= 0 && Array.TrueForAll(d.EventDays, r => r == BookRefusal.NoVenue)) (_venue, wanted, fresh) = (-1, null, false);
        d.EventPick = wanted;

        _where.Visible = _kind is not null and not EventKind.Election;
        _venueName.Text = _venue >= 0 ? L10n.T(_venueKind.ToString()) : _venueNote ?? "–";
        _days.Visible = wanted is not null;
        _firstDay = d.Day - 1 + EventSpecs.BookFromDays;
        for (var i = 0; i < Days && _days.Visible; i++)
        {
            var shown = _firstDay + i + 1;
            var why = fresh ? d.EventDays[i] : BookRefusal.TooSoon;
            var b = _dayButtons[i];
            b.Text = $"{L10n.Weekday(shown)}\n{shown}";
            b.Disabled = why != BookRefusal.None;
            b.TooltipText = !fresh || why == BookRefusal.None ? "" : L10n.T("event.refuse." + why);
        }

        _now.Visible = d.EventOn is not null;
        if (d.EventOn is { } on)
        {
            _nowIcon.Texture = Icons.Texture(Icon(on.Kind), 40, Tint);
            _nowText.Text = $"{Name(on.Kind, on.Size)}   {d.EventAdmitted:#,0} / {d.EventPlanned:#,0}";
        }
        List(d, relabel);
    }

    /// <summary>The events booked and those held, rebuilt only when they change.</summary>
    private void List(HudData d, bool relabel)
    {
        var key = new StringBuilder();
        key.Append(d.Day).Append(';');
        foreach (var b in d.Booked) key.Append(b).Append(';');
        foreach (var r in d.Held) key.Append(r).Append(';');
        if (!relabel && key.ToString() == _listed) return;
        _listed = key.ToString();
        foreach (var c in _list.GetChildren()) c.QueueFree();
        foreach (var b in d.Booked)
        {
            if (d.EventOn == b) continue;
            var line = NewLine(b.Kind);
            Hud.NewLabel(line, 15).Text = $"{L10n.Date(b.Day + 1)} {L10n.Weekday(b.Day + 1)}";
            Hud.NewLabel(line, 15, Soft).Text = Name(b.Kind, b.Size);
            line.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            Hud.NewLabel(line, 14, Soft).Text = string.Format(L10n.T("event.inDays"), b.Day + 1 - d.Day);
        }
        foreach (var r in d.Held)
        {
            var line = NewLine(r.Kind);
            line.Modulate = new Color(1, 1, 1, 0.8f);
            Hud.NewLabel(line, 14, Soft).Text = Name(r.Kind, r.Size);
            Hud.NewLabel(line, 14).Text = $"{r.Admitted:#,0} / {r.Planned:#,0}";
            line.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            var net = r.Net;
            Hud.NewLabel(line, 14, net >= 0 ? Palette.Good : Palette.Bad).Text = $"{(net >= 0 ? "+" : "−")}{Math.Abs(net):#,0}";
        }
    }

    private HBoxContainer NewLine(EventKind kind)
    {
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 8);
        _list.AddChild(line);
        Hud.NewIcon(line, Icon(kind), 18, Tint);
        return line;
    }
}
