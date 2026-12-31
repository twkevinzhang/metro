using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>A chart that is also the switch for the map of the same thing: a click paints the city in its colours, another gives the plain city back.</summary>
public sealed partial class MapChart : PanelContainer
{
    /// <summary>All but the name and the figure, which stay when the chart is folded.</summary>
    public readonly VBoxContainer Body = new() { MouseFilter = MouseFilterEnum.Pass };
    private readonly VBoxContainer _head = new() { MouseFilter = MouseFilterEnum.Pass };
    private readonly StyleBoxFlat _face;
    private readonly bool _chosen;
    internal bool Chosen => _chosen;
    private bool _folded;
    /// <summary>How high it was when it last showed all of itself.</summary>
    private float _tall;

    public MapChart(Domains maps, string view)
    {
        var views = Domains.Views[maps.Current];
        var index = Array.FindIndex(views, v => v.Key == view);
        var chosen = _chosen = maps.ViewIndex == index;
        var rest = chosen ? 0.09f : 0.03f;
        _face = new StyleBoxFlat
        {
            BgColor = new Color(1, 1, 1, rest),
            BorderColor = chosen ? new Color(0.35f, 0.65f, 1f) : Colors.Transparent,
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
            ContentMarginLeft = 9, ContentMarginRight = 9, ContentMarginTop = 6, ContentMarginBottom = 7,
        };
        AddThemeStyleboxOverride("panel", _face);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        TooltipText = L10n.Tip("view." + view);
        Body.AddThemeConstantOverride("separation", 4);
        var all = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        all.AddThemeConstantOverride("separation", 4);
        all.AddChild(_head);
        all.AddChild(Body);
        AddChild(all);
        if (!TouchMode.On) MouseEntered += () => _face.BgColor = new Color(1, 1, 1, 0.13f);
        MouseExited += () => _face.BgColor = new Color(1, 1, 1, rest);
        // the panel is made anew for the other map, and this chart with it
        Hud.OnTap(this, () => Callable.From(() => maps.SetView(chosen ? 0 : index)).CallDeferred());
    }

    /// <summary>Folds charts down to their names and figures, the last ones first, until the panel is no higher than there is room; never the one of the open map.</summary>
    /// <param name="high">The height of the panel as it is.</param>
    public static void Fit(IReadOnlyList<MapChart> charts, float high, float room)
    {
        // as high as it would be with every one of them open
        foreach (var c in charts)
        {
            if (c._folded) high += c._tall - c.GetCombinedMinimumSize().Y;
            else c._tall = c.GetCombinedMinimumSize().Y;
        }
        for (var i = charts.Count - 1; i >= 0; i--)
        {
            var c = charts[i];
            var saved = c._tall - c._head.GetCombinedMinimumSize().Y - c._face.GetMinimumSize().Y;
            var fold = !c._chosen && high > room && saved > 1;
            if (fold) high -= saved;
            if (fold == c._folded) continue;
            c._folded = fold;
            c.Body.Visible = !fold;
        }
    }

    /// <summary>Takes everything out, to be put together anew.</summary>
    public void Clear()
    {
        foreach (var part in new[] { _head, Body })
            foreach (var c in part.GetChildren())
            {
                part.RemoveChild(c);
                c.QueueFree();
            }
    }

    /// <summary>What the chart is about, and its one figure at the right.</summary>
    public Label Head(string icon, string? title, Color? tint = null)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        row.AddThemeConstantOverride("separation", 7);
        _head.AddChild(row);
        var pale = new Color(0.78f, 0.83f, 0.9f);
        Hud.NewIcon(row, icon, title is null ? 14 : 17, tint ?? pale);
        if (title is not null)
        {
            var name = Hud.NewLabel(row, 14, pale);
            name.Text = L10n.T(title);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        }
        return Hud.NewLabel(row, title is null ? 19 : 16, title is null ? tint : null);
    }
}

/// <summary>Charts that say what is under the mouse.</summary>
public abstract partial class Chart : Control
{
    protected const int TextSize = 13;
    protected static readonly Color Pale = new(0.78f, 0.83f, 0.9f), Ink = new(0.05f, 0.07f, 0.1f, 0.85f);

    protected Chart(float height)
    {
        CustomMinimumSize = new Vector2(0, height);
        MouseFilter = MouseFilterEnum.Pass;
        // an empty text asks nobody: what is under the mouse is looked up when it stops
        TooltipText = " ";
    }

    protected abstract string? At(Vector2 at);

    /// <summary>What is under the mouse, or what the chart as a whole is about.</summary>
    public override string _GetTooltip(Vector2 at) => At(at) ?? Around();

    private string Around()
    {
        for (var up = GetParent(); up is not null; up = up.GetParent())
            if (up is MapChart chart) return chart.TooltipText;
        return "";
    }

    protected float WidthOf(string text) => GetThemeDefaultFont().GetStringSize(text, fontSize: TextSize).X;

    protected void Write(string text, float x, float baseline, Color color) => DrawString(GetThemeDefaultFont(), new Vector2(x, baseline), text, fontSize: TextSize, modulate: color);
}

/// <summary>A bar cut into what it is made of, as long as it is much: two of them on one scale can be compared at a glance.</summary>
public sealed partial class SliceBar(float thick = 26, bool shares = false) : Chart(thick + 18)
{
    private List<Slice> _slices = [];
    private long _full = 1, _rest;
    private Dictionary<string, string> _more = [];
    private string? _unit;
    /// <summary>Told which <see cref="Slice.Row"/> is under the mouse, -1 for none.</summary>
    public Action<int>? Pointed;

    public override void _Ready() => MouseExited += () => Pointed?.Invoke(-1);

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion move) Pointed?.Invoke(Under(move.Position)?.Row ?? -1);
    }

    /// <param name="full">What the whole width stands for.</param>
    /// <param name="rest">What is written into the room that is left, for a bar of money: how much more came in than went out, or the other way round.</param>
    /// <param name="more">A line more for the tip of a slice.</param>
    /// <param name="unit">The text key of what is counted.</param>
    public void Set(List<Slice> slices, long full, long rest = 0, Dictionary<string, string>? more = null, string? unit = null)
    {
        (_slices, _full, _rest, _more, _unit) = (slices, Math.Max(1, full), rest, more ?? [], unit);
        // no line for the figures where none of them has room; before it is laid out the bar is as wide as its panel
        var wide = Size.X > 0 ? Size.X : Hud.FiguresWide - 22;
        var said = slices.Exists(s => WidthOf(Said(s)) <= s.Amount / (double)_full * wide - 2);
        CustomMinimumSize = new Vector2(0, said ? thick + 18 : thick);
        QueueRedraw();
    }

    private IEnumerable<(Slice Slice, float From, float To)> Laid()
    {
        var x = 0.0;
        foreach (var s in _slices)
        {
            var wide = s.Amount / (double)_full * Size.X;
            yield return (s, (float)x, (float)(x + wide));
            x += wide;
        }
    }

    private string Said(Slice s) => shares ? $"{s.Amount * 100.0 / _full:0}%" : s.Amount.ToString("#,0");

    private Slice? Under(Vector2 at)
    {
        // a sliver can be pointed at from beside it
        var near = Laid().Where(l => at.X >= l.From - 2 && at.X <= l.To + 2).OrderBy(l => Mathf.Abs((l.From + l.To) / 2 - at.X)).ToList();
        return near.Count == 0 ? null : near[0].Slice;
    }

    protected override string? At(Vector2 at)
    {
        if (Under(at) is not { } s) return null;
        var why = L10n.Tip(s.Key);
        var cut = why.IndexOf('\n');
        var text = $"{L10n.T(s.Key)}  {(s.Lost ? "−" : "")}{(_unit is null ? s.Amount.ToString("#,0") : string.Format(L10n.T(_unit), s.Amount.ToString("#,0")))}{(cut < 0 ? "" : why[cut..])}";
        return _more.TryGetValue(s.Key, out var more) ? text + "\n" + more : text;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(0, 0, Size.X, thick), new Color(1, 1, 1, 0.05f));
        var end = 0f;
        foreach (var (s, from, to) in Laid())
        {
            end = to;
            var wide = to - from;
            // a hair of the ground between neighbours, unless that is all there is
            var box = new Rect2(from, 0, wide > 4 ? wide - 2 : Mathf.Max(wide, 1.5f), thick);
            if (s.Lost) DrawRect(box.Grow(-1), s.Color, false, 2);
            else DrawRect(box, s.Color);
            if (s.Icon[0] == '#')
            {
                var word = s.Icon[1..];
                if (wide > WidthOf(word) + 4) Write(word, from + (box.Size.X - WidthOf(word)) / 2, thick / 2 + 5, Ink);
            }
            else if (wide >= 24)
                DrawTextureRect(Icons.Texture(s.Icon, 32, s.Lost ? s.Color : Ink), new Rect2(from + box.Size.X / 2 - 8, thick / 2 - 8, 16, 16), false);
            var text = Said(s);
            var w = WidthOf(text);
            if (w <= wide - 2) Write(text, from + (box.Size.X - w) / 2, thick + 14, Pale);
        }
        if (_rest == 0) return;
        var tone = _rest > 0 ? Palette.Good : Palette.Bad;
        var left = $"{(_rest > 0 ? "+" : "−")}{Math.Abs(_rest):#,0}";
        if (Size.X - end > WidthOf(left) + 8) Write(left, end + (Size.X - end - WidthOf(left)) / 2, thick / 2 + 5, tone);
    }
}

/// <summary>How many people something takes how long to reach, the short times green and the long ones red, with a mark at the average.</summary>
/// <param name="step">Minutes to a column; the last takes all beyond.</param>
/// <param name="every">Minutes between the figures under it.</param>
public sealed partial class MinutesCurve(int step, int every, Func<float, Color> tone) : Chart(70)
{
    private const float Foot = 17;
    private int[] _count = [];
    private float _average;

    public void Set(int[] count, float average)
    {
        (_count, _average) = (count, average);
        QueueRedraw();
    }

    protected override string? At(Vector2 at)
    {
        if (_count.Length == 0 || _count.Sum() == 0) return null;
        var i = Math.Clamp((int)(at.X / Size.X * _count.Length), 0, _count.Length - 1);
        var from = i * step;
        return string.Format(L10n.T(i == _count.Length - 1 ? "folk.minutes.last" : "folk.minutes"), from, from + step, _count[i].ToString("#,0"));
    }

    public override void _Draw()
    {
        var ground = Size.Y - Foot;
        DrawLine(new Vector2(0, ground), new Vector2(Size.X, ground), new Color(1, 1, 1, 0.25f), 1);
        if (_count.Length == 0) return;
        var wide = Size.X / _count.Length;
        var most = Math.Max(1, _count.Max());
        for (var i = 0; i < _count.Length; i++)
        {
            if (_count[i] == 0) continue;
            var high = Mathf.Max(2, (ground - 4) * _count[i] / most);
            DrawRect(new Rect2(i * wide, ground - high, wide - 2, high), tone((i + 0.5f) * step));
        }
        for (var at = 0; at < (_count.Length - 1) * step; at += every) Write(at.ToString(), at / (float)step * wide, Size.Y - 3, Pale with { A = 0.7f });
        var last = $"{(_count.Length - 1) * step}+";
        Write(last, Size.X - WidthOf(last), Size.Y - 3, Pale with { A = 0.7f });
        if (_average <= 0) return;
        var x = Mathf.Min(_average / step, _count.Length) * wide;
        DrawLine(new Vector2(x, 0), new Vector2(x, ground), Colors.White, 2);
        DrawColoredPolygon([new(x - 5, 0), new(x + 5, 0), new(x, 6)], Colors.White);
    }
}

/// <summary>A column for each of many places, the fullest first, with a line where a place cannot take more.</summary>
public sealed partial class PillarRow() : Chart(54)
{
    private List<Pillar> _pillars = [];
    private float? _limit;

    public void Set(List<Pillar> pillars, float? limit)
    {
        (_pillars, _limit) = (pillars, limit);
        QueueRedraw();
    }

    private float Wide => Mathf.Min(16, Size.X / Math.Max(1, _pillars.Count));

    protected override string? At(Vector2 at) => (int)(at.X / Wide) is var i && i < _pillars.Count ? _pillars[i].Text : null;

    public override void _Draw()
    {
        // room above for what goes beyond the line
        float Top(float high) => Size.Y - 1 - (Size.Y - 5) * Mathf.Clamp(high, 0, 1);
        DrawLine(new Vector2(0, Size.Y - 0.5f), new Vector2(Size.X, Size.Y - 0.5f), new Color(1, 1, 1, 0.25f), 1);
        for (var i = 0; i < _pillars.Count; i++)
        {
            // an empty place is there all the same
            var top = Mathf.Min(Top(_pillars[i].High), Size.Y - 3);
            DrawRect(new Rect2(i * Wide, top, Mathf.Max(1.5f, Wide - 2), Size.Y - 1 - top), _pillars[i].Color);
        }
        if (_limit is { } limit && _pillars.Count > 0) DrawDashedLine(new Vector2(0, Top(limit)), new Vector2(Size.X, Top(limit)), new Color(1, 1, 1, 0.55f), 1.5f, 5);
    }
}

/// <summary>Posts nobody fills to the left of the middle, people without a post to the right, on one scale.</summary>
public sealed partial class WorkScale() : Chart(22)
{
    private int _open, _jobless;

    public void Set(int open, int jobless)
    {
        (_open, _jobless) = (open, jobless);
        QueueRedraw();
    }

    protected override string At(Vector2 at) => at.X < Size.X / 2 ? $"{L10n.T("stat.open")}  {_open:#,0}\n{L10n.T("stat.open.d")}" : $"{L10n.T("stat.jobless")}  {_jobless:#,0}\n{L10n.T("stat.jobless.d")}";

    public override void _Draw()
    {
        var mid = Mathf.Round(Size.X / 2);
        var most = Math.Max(1, Math.Max(_open, _jobless));
        // the figures stand in the way of neither bar
        var room = mid - 52;
        float Long(int n) => n == 0 ? 0 : Mathf.Max(2, room * n / most);
        DrawRect(new Rect2(mid - Long(_open), 2, Long(_open), Size.Y - 4), Domains.OpenBar);
        DrawRect(new Rect2(mid, 2, Long(_jobless), Size.Y - 4), Domains.IdleBar);
        DrawLine(new Vector2(mid, 0), new Vector2(mid, Size.Y), new Color(1, 1, 1, 0.6f), 1);
        var (open, idle) = (_open.ToString("#,0"), _jobless.ToString("#,0"));
        Write(open, mid - Long(_open) - WidthOf(open) - 6, Size.Y / 2 + 5, Colors.White);
        Write(idle, mid + Long(_jobless) + 6, Size.Y / 2 + 5, Colors.White);
    }
}

/// <summary>One bar for the whole hundred: white is how happy the city is, with its face at the end of it, and then what each part takes away, in its colour.</summary>
public sealed partial class MoodScale() : Chart(Top + Thick + 24)
{
    private const float FaceSize = 30, Top = 36, Thick = 20;
    private int _now = -1, _park;
    private int[] _lost = [];
    private bool _protest;

    /// <param name="now">The happiness in per cent, below 0 when it is not known.</param>
    /// <param name="park">How much of it the central park has added.</param>
    public void Set(int now, int[] lost, bool protest, int park = 0)
    {
        (_now, _lost, _protest, _park) = (now, lost, protest, park);
        QueueRedraw();
    }

    private float X(float percent) => Size.X * percent / 100;

    protected override string? At(Vector2 at)
    {
        if (_now < 0) return null;
        if (at.X <= X(_now)) return at.X > X(_now - _park) ? $"{L10n.T(nameof(BuildingKind.CentralPark))}  +{_park}%" : null;
        float to = _now;
        for (var i = 0; i < _lost.Length; i++)
            if (at.X <= X(to += _lost[i])) return Hud.MoodTip(i, _lost[i]);
        return null;
    }

    public override void _Draw()
    {
        // not laid out yet
        if (Size.X <= FaceSize) return;
        DrawRect(new Rect2(0, Top, Size.X, Thick), new Color(1, 1, 1, 0.05f));
        if (_now >= 0)
        {
            float from = _now;
            if (_now > 0) DrawRect(new Rect2(0, Top, Mathf.Max(1, X(_now) - 2), Thick), new Color(0.91f, 0.93f, 0.96f));
            if (_park > 0) DrawRect(new Rect2(X(_now - _park), Top, Mathf.Max(1, X(_park) - 2), Thick), Domains.Good);
            for (var i = 0; i < _lost.Length; i++)
            {
                if (_lost[i] == 0) continue;
                var (left, wide) = (X(from), X(_lost[i]));
                DrawRect(new Rect2(left, Top, wide > 4 ? wide - 2 : Mathf.Max(wide, 1.5f), Thick), Hud.MoodRows[i].Tint);
                if (wide >= 24) DrawTextureRect(Icons.Texture(Hud.MoodRows[i].Icon, 32, Ink), new Rect2(left + wide / 2 - 9, Top + Thick / 2 - 8, 16, 16), false);
                from += _lost[i];
            }
            var at = Mathf.Clamp(X(_now) - FaceSize / 2, 0, Size.X - FaceSize);
            DrawTextureRect(Icons.Texture(Hud.Face(_now / 100f), 60, Hud.MoodTone(_now / 100f)), new Rect2(at, 0, FaceSize, FaceSize), false);
        }
        Line(Happiness.StartsBelow, "mood.starts", Palette.Bad.Lightened(0.15f), _protest ? -1 : 0);
        if (_protest) Line(Happiness.EndsAt, "mood.ends", Colors.White, 1);
        Line(Happiness.GrowsFrom, "mood.grows", Domains.Good.Lightened(0.2f), 0);
    }

    /// <param name="side">Which way the word goes from the line: -1 left, 0 under it, 1 right.</param>
    private void Line(float share, string key, Color color, int side)
    {
        var x = X(share * 100);
        // dark on both sides, for the line crosses white as well as colours
        DrawRect(new Rect2(x - 2, Top - 4, 4, Thick + 8), new Color(0.07f, 0.09f, 0.12f, 0.8f));
        DrawRect(new Rect2(x - 1, Top - 4, 2, Thick + 8), color);
        var text = L10n.T(key);
        Write(text, Mathf.Min(Size.X - WidthOf(text), side switch { -1 => x + 4 - WidthOf(text), 1 => x - 4, _ => x - WidthOf(text) / 2 }), Top + Thick + 18, color);
    }
}
