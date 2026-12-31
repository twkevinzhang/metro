using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// The tray of events. What is booked stands at the top. Below it a kind is picked, then how large and on which day, in any order;
/// nothing is paid before the button at the bottom is pressed. What the last ones brought is listed while nothing is in hand.
/// </summary>
public partial class EventPanel : VBoxContainer
{
    public static readonly Color Tint = new(1f, 0.78f, 0.32f);
    private static readonly Color Soft = new(0.8f, 0.85f, 0.92f);
    private static readonly EventKind[] Kinds = [EventKind.Election, EventKind.Sports, EventKind.Concert];
    private static readonly EventSize[] Sizes = [EventSize.Small, EventSize.Medium, EventSize.Large];
    public const int Days = EventSpecs.BookToDays - EventSpecs.BookFromDays + 1;
    private const float Wide = 620;

    private readonly Button[] _kinds = new Button[EventSpecs.Kinds];
    private readonly EventSize[] _sizes = new EventSize[EventSpecs.Kinds];
    private readonly Button[] _sizeButtons = new Button[Sizes.Length];
    private readonly VBoxContainer _plan, _list, _past;
    private readonly HBoxContainer _sizeRow, _now;
    private readonly Ask _when;
    private readonly Label _why, _nowText, _hours, _people, _takings, _boost;
    private readonly Control _boostBox;
    private readonly TextureRect _nowIcon;
    private readonly Button[] _dayButtons = new Button[Days];
    private readonly Button _hold;
    private readonly Action _picked, _dropped;
    private readonly Action<ISimCommand> _send;
    private readonly Action<Int2, int> _look;

    private EventKind? _kind;
    private int _day = -1;
    /// <summary>The order has gone out and the city has yet to answer.</summary>
    private bool _sent;
    private string _listed = "";
    private int _language = -1;
    private Booking? _new;

    /// <summary>The kind of event in hand, if any.</summary>
    public EventKind? InHand => _kind;
    /// <summary>The first day that can be booked, as the clock counts them.</summary>
    private int _firstDay;

    public static string Icon(EventKind k) => k switch { EventKind.Concert => "music", EventKind.Sports => "ball", _ => "vote" };

    /// <summary>The name of an event, with its size where it has one.</summary>
    public static string Name(EventKind k, EventSize s) =>
        k == EventKind.Election ? L10n.T("event." + k) : string.Format(L10n.T("event.sized"), L10n.T("event." + k), L10n.T("event.size." + s));

    /// <summary>How soon it is, seen from a day as the player counts them.</summary>
    public static string Until(Booking b, int today) => b.Day + 1 <= today ? L10n.T("event.today") : string.Format(L10n.T("event.inDays"), b.Day + 1 - today);

    /// <summary>A line of the plan with an icon before it, framed in gold for as long as it has no answer.</summary>
    private sealed class Ask
    {
        public readonly PanelContainer Box = new();
        public readonly HBoxContainer Row = new();
        private readonly StyleBoxFlat _frame = new()
        {
            BgColor = Colors.Transparent, BorderColor = Tint,
            CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 6, ContentMarginBottom = 6,
        };

        public Ask(Control parent, string icon)
        {
            Box.AddThemeStyleboxOverride("panel", _frame);
            parent.AddChild(Box);
            Row.AddThemeConstantOverride("separation", 8);
            Box.AddChild(Row);
            Hud.NewIcon(Row, icon, 20, Tint);
        }

        public bool Missing
        {
            set
            {
                _frame.BorderColor = value ? Tint : new Color(1, 1, 1, 0.06f);
                _frame.BgColor = value ? Tint with { A = 0.1f } : Colors.Transparent;
            }
        }
    }

    /// <param name="picked">A kind of event is in hand: the place it is held at lights up on the map.</param>
    /// <param name="dropped">Nothing is in hand any more.</param>
    /// <param name="look">Shows a building of so many cells on the map.</param>
    public EventPanel(Action picked, Action dropped, Action<ISimCommand> send, Action<Int2, int> look)
    {
        (_picked, _dropped, _send, _look) = (picked, dropped, send, look);
        AddThemeConstantOverride("separation", 8);
        CustomMinimumSize = new Vector2(Wide, 0);

        _now = new HBoxContainer { Visible = false };
        _now.AddThemeConstantOverride("separation", 8);
        AddChild(_now);
        _nowIcon = Hud.NewIcon(_now, "music", 20, Tint);
        _nowText = Hud.NewLabel(_now, 16);
        _list = new VBoxContainer();
        _list.AddThemeConstantOverride("separation", 4);
        AddChild(_list);

        var kinds = new HBoxContainer();
        kinds.AddThemeConstantOverride("separation", 8);
        AddChild(kinds);
        var group = new ButtonGroup { AllowUnpress = true };
        foreach (var k in Kinds)
        {
            var b = _kinds[(int)k] = Hud.NewButton(kinds, Icon(k), Tint, 22, toggle: true);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.ButtonGroup = group;
            b.CustomMinimumSize = TouchMode.AtLeast(0, 42);
            (b.ExpandIcon, b.IconAlignment) = (false, HorizontalAlignment.Left);
            b.AddThemeFontSizeOverride("font_size", 16);
            b.AddThemeConstantOverride("icon_max_width", 22);
            b.Pressed += () =>
            {
                if (b.ButtonPressed) Pick(k);
                else Drop(tell: true);
            };
        }
        _why = Hud.NewLabel(this, 14, Soft);

        _plan = new VBoxContainer { Visible = false };
        _plan.AddThemeConstantOverride("separation", 8);
        AddChild(_plan);
        _sizeRow = new HBoxContainer();
        _sizeRow.AddThemeConstantOverride("separation", 8);
        _plan.AddChild(_sizeRow);
        var sizes = new ButtonGroup();
        foreach (var s in Sizes)
        {
            var b = _sizeButtons[(int)s] = Hud.NewTextButton(_sizeRow, 15, toggle: true);
            b.ButtonGroup = sizes;
            b.CustomMinimumSize = TouchMode.AtLeast(0, 38);
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.Pressed += () =>
            {
                if (_kind is { } k) _sizes[(int)k] = s;
            };
        }
        _when = new Ask(_plan, "clock");
        var days = new HBoxContainer();
        days.AddThemeConstantOverride("separation", 2);
        _when.Row.AddChild(days);
        for (var i = 0; i < Days; i++)
        {
            var offset = i;
            var b = _dayButtons[i] = Hud.NewTextButton(days, 13, toggle: true);
            b.CustomMinimumSize = TouchMode.AtLeast(42, 46);
            foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
                if (b.GetThemeStylebox(state).Duplicate() is StyleBoxFlat box)
                {
                    (box.ContentMarginLeft, box.ContentMarginRight) = (4, 4);
                    b.AddThemeStyleboxOverride(state, box);
                }
            b.Pressed += () => _day = b.ButtonPressed ? _firstDay + offset : -1;
        }

        var sums = new HBoxContainer();
        sums.AddThemeConstantOverride("separation", 26);
        _plan.AddChild(sums);
        (_hoursBox, _hours) = Sum(sums, "clock", Soft);
        (_peopleBox, _people) = Sum(sums, "people", Soft);
        (var takings, _takings) = Sum(sums, "coin", new Color(1f, 0.82f, 0.3f));
        (_boostBox, _boost) = Sum(sums, "zoneC", Palette.ZoneC);
        _takingsBox = takings;

        _hold = Hud.NewTextButton(_plan, 18);
        _hold.CustomMinimumSize = new Vector2(0, 46);
        var on = new StyleBoxFlat { BgColor = Tint, CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9 };
        var lit = (StyleBoxFlat)on.Duplicate();
        lit.BgColor = Tint.Lightened(0.3f);
        foreach (var (state, box) in new[] { ("normal", on), ("hover", lit), ("pressed", lit) }) _hold.AddThemeStyleboxOverride(state, box);
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color" }) _hold.AddThemeColorOverride(state, new Color(0.1f, 0.1f, 0.12f));
        _hold.Pressed += Hold;

        _past = new VBoxContainer();
        _past.AddThemeConstantOverride("separation", 4);
        AddChild(_past);
    }

    private readonly Control _takingsBox, _hoursBox, _peopleBox;

    private static (Control Box, Label Value) Sum(Control parent, string icon, Color tint)
    {
        var box = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        box.AddThemeConstantOverride("separation", 6);
        parent.AddChild(box);
        Hud.NewIcon(box, icon, 18, tint);
        return (box, Hud.NewLabel(box, 16));
    }

    /// <summary>Takes a kind of event in hand (development checks).</summary>
    internal void Take(EventKind k) => Pick(k);

    private void Pick(EventKind k)
    {
        (_kind, _sent, _goThere) = (k, false, true);
        _picked();
    }

    private bool _goThere;

    /// <summary>Lets go of whatever was about to be booked.</summary>
    public void Drop() => Drop(tell: false);

    private void Drop(bool tell)
    {
        if (_kind is null) return;
        _kinds[(int)_kind.Value].SetPressedNoSignal(false);
        _kind = null;
        (_day, _sent) = (-1, false);
        if (tell) _dropped();
    }

    private void Hold()
    {
        if (_kind is not { } k || _day < 0) return;
        _sent = true;
        _send(new BookEvent(k, _sizes[(int)k], _day));
    }

    /// <summary>The city took the order: nothing is in hand any more, and the event shines in the list for a while.</summary>
    public void Taken(Booking b)
    {
        _new = b;
        _listed = "";
        Drop(tell: true);
    }

    /// <summary>The city would not have it: what stands in the way shows by itself.</summary>
    public void Refused() => _sent = false;

    /// <summary>Points to press (for the automated playtest).</summary>
    internal Vector2 KindPoint(EventKind k) => _kinds[(int)k].GetGlobalRect().GetCenter();
    internal Vector2 HoldPoint => _hold.GetGlobalRect().GetCenter();
    internal bool CanHold => _hold.IsVisibleInTree() && !_hold.Disabled;
    internal Vector2? FreeDayPoint => Array.Find(_dayButtons, b => !b.Disabled)?.GetGlobalRect().GetCenter();

    public void Show(HudData d)
    {
        var relabel = _language != Settings.Language;
        _language = Settings.Language;
        var can = d.EventVenue is not null;
        if (!can) Drop(tell: true);
        _why.Visible = !can;
        if (!can) _why.Text = L10n.T(d.EventVenueCutOff ? "event.refuse.NoVenue" : "Events.locked");
        foreach (var k in Kinds)
        {
            var b = _kinds[(int)k];
            b.Disabled = !can;
            b.Modulate = new Color(1, 1, 1, can ? 1 : 0.45f);
            if (!relabel) continue;
            b.Text = L10n.T("event." + k);
            b.TooltipText = L10n.Tip("event." + k);
        }
        if (relabel)
        {
            _boostBox.TooltipText = L10n.T("event.boost");
            _takingsBox.TooltipText = L10n.T("event.full");
            _hoursBox.TooltipText = L10n.T("event.when");
            _peopleBox.TooltipText = L10n.T("event.crowd");
            _now.MouseFilter = MouseFilterEnum.Stop;
            _now.TooltipText = L10n.T("event.now");
            _when.Row.MouseFilter = MouseFilterEnum.Stop;
            _when.Row.TooltipText = L10n.T("event.day");
            foreach (var s in Sizes) _sizeButtons[(int)s].TooltipText = L10n.T("event.sizes");
        }
        _firstDay = d.Day - 1 + EventSpecs.BookFromDays;
        _plan.Visible = _kind is not null;
        _past.Visible = _kind is null;
        if (_kind is { } inHand) Plan(d, inHand);
        else d.EventPick = null;

        _now.Visible = d.EventOn is not null;
        if (d.EventOn is { } on)
        {
            _nowIcon.Texture = Icons.Texture(Icon(on.Kind), 40, Tint);
            _nowText.Text = $"{Name(on.Kind, on.Size)}   {d.EventAdmitted:#,0} / {d.EventPlanned:#,0}";
        }
        List(d, relabel);
    }

    private void Plan(HudData d, EventKind k)
    {
        var election = k == EventKind.Election;
        var size = _sizes[(int)k];
        _sizeRow.Visible = !election;
        foreach (var s in Sizes)
        {
            _sizeButtons[(int)s].Text = $"{L10n.T("event.size." + s)}  {EventSpecs.Audience(k, s):#,0}";
            _sizeButtons[(int)s].SetPressedNoSignal(s == size);
        }

        if (_goThere && d.EventVenue is { } hall) _look(hall.Cell, hall.Size);
        _goThere = false;

        // the answers on screen are for what was asked last time round
        var wanted = (k, size);
        var fresh = d.EventPick == wanted;
        d.EventPick = wanted;
        var refusal = BookRefusal.None;
        if (_day < _firstDay || _day >= _firstDay + Days) _day = -1;
        for (var i = 0; i < Days; i++)
        {
            var day = _firstDay + i;
            var b = _dayButtons[i];
            b.Text = $"{L10n.Weekday(day + 1)}\n{day + 1}";
            if (fresh)
            {
                // the fee is a matter for the button that pays it
                var why = d.EventDays[i];
                b.Disabled = why is not (BookRefusal.None or BookRefusal.NoMoney);
                b.TooltipText = L10n.T(b.Disabled ? "event.refuse." + why : "event.free");
                if (day == _day) refusal = why;
                if (day == _day && b.Disabled) _day = -1;
            }
            b.SetPressedNoSignal(day == _day);
        }
        var (from, to) = EventSpecs.Doors(k);
        _hours.Text = election ? $"{from / 60}–{to / 60}" : $"{from / 60}–{to / 60} → {EventSpecs.EndsAt(k) / 60}";
        var people = election ? (int)(d.Population * EventSpecs.ElectionTurnout) : EventSpecs.Audience(k, size);
        _people.Text = people.ToString("#,0");
        _takings.Text = $"+{(long)people * EventSpecs.PerHead(k):#,0}";
        _boostBox.Visible = !election;
        _boost.Text = $"×{EventSpecs.ShopBoost(k, size)}";

        _when.Missing = _day < 0;
        var fee = EventSpecs.Fee(k, size);
        var poor = d.Money < fee;
        _hold.Text = $"{L10n.T(poor ? "event.refuse.NoMoney" : "event.hold")}   −{fee:#,0}";
        _hold.Disabled = _sent || poor || _day < 0 || !fresh || refusal != BookRefusal.None;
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
        foreach (var c in _past.GetChildren()) c.QueueFree();
        foreach (var b in d.Booked)
        {
            if (d.EventOn == b) continue;
            var line = NewLine(_list, b.Kind);
            line.TooltipText = L10n.T("event.coming");
            Hud.NewLabel(line, 15).Text = $"{L10n.Date(b.Day + 1)} {L10n.Weekday(b.Day + 1)}";
            Hud.NewLabel(line, 15, Soft).Text = Name(b.Kind, b.Size);
            line.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            Hud.NewLabel(line, 14, Soft).Text = Until(b, d.Day);
            if (b != _new) continue;
            _new = null;
            Shine(line);
        }
        foreach (var r in d.Held)
        {
            var line = NewLine(_past, r.Kind);
            line.TooltipText = L10n.T("event.gone");
            line.Modulate = new Color(1, 1, 1, 0.8f);
            Hud.NewLabel(line, 14, Soft).Text = Name(r.Kind, r.Size);
            Hud.NewLabel(line, 14).Text = $"{r.Admitted:#,0} / {r.Planned:#,0}";
            line.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            var net = r.Net;
            Hud.NewLabel(line, 14, net >= 0 ? Palette.Good : Palette.Bad).Text = $"{(net >= 0 ? "+" : "−")}{Math.Abs(net):#,0}";
        }
    }

    /// <summary>Lights a line up behind its words, and lets it fade.</summary>
    private static void Shine(Control line)
    {
        var glow = new Panel { ShowBehindParent = true, MouseFilter = MouseFilterEnum.Ignore };
        glow.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Tint with { A = 0.55f }, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6 });
        // a child of a label, or the row would give it a column of its own
        line.GetChild<Control>(0).AddChild(glow);
        line.Resized += () => glow.Size = line.Size;
        glow.Size = line.Size;
        var tween = glow.CreateTween();
        tween.TweenInterval(0.8);
        tween.TweenProperty(glow, "modulate:a", 0f, 2.2f);
    }

    private static HBoxContainer NewLine(Control list, EventKind kind)
    {
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        line.AddThemeConstantOverride("separation", 8);
        list.AddChild(line);
        Hud.NewIcon(line, Icon(kind), 18, Tint);
        return line;
    }
}
