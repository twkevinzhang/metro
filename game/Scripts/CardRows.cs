using System;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>A bar on the building card, with a red line where whoever is there would start to leave; or, in cells, a square for each of a few things.</summary>
public sealed partial class Meter : Control
{
    private const float Thick = 8;
    private float _value, _limit = -1;
    private int _cells;
    private Color _color;
    private StyleBoxFlat _back = null!, _fill = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(60, 16);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        StyleBoxFlat Round(Color c) => new() { BgColor = c, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 };
        (_back, _fill) = (Round(new Color(1, 1, 1, 0.12f)), Round(Colors.White));
    }

    /// <param name="value">How much of the bar is filled, 0 to 1.</param>
    /// <param name="limit">Where the red line stands, 0 to 1; below 0 for none.</param>
    /// <param name="cells">So many squares in place of a bar; 0 for a bar.</param>
    public void Set(float value, Color color, float limit = -1, int cells = 0)
    {
        value = Mathf.Clamp(value, 0, 1);
        if (value == _value && color == _color && limit == _limit && cells == _cells) return;
        (_value, _color, _limit, _cells) = (value, color, limit, cells);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var top = (Size.Y - Thick) / 2;
        _fill.BgColor = _color;
        if (_cells > 0)
        {
            const float gap = 3;
            var wide = Mathf.Min(12, (Size.X - gap * (_cells - 1)) / _cells);
            var lit = Mathf.RoundToInt(_value * _cells);
            for (var i = 0; i < _cells; i++) DrawRect(new Rect2(i * (wide + gap), top - 1, wide, Thick + 2), i < lit ? _color : new Color(1, 1, 1, 0.14f));
            return;
        }
        DrawStyleBox(_back, new Rect2(0, top, Size.X, Thick));
        if (_value > 0) DrawStyleBox(_fill, new Rect2(0, top, Mathf.Max(3, Size.X * _value), Thick));
        if (_limit >= 0) DrawRect(new Rect2(Mathf.Clamp(Size.X * _limit, 1, Size.X - 1) - 1, 0, 2, Size.Y), Palette.Bad.Lightened(0.15f));
    }
}

/// <summary>A line of the building card: what it is, a bar, and the figure at the right edge.</summary>
public sealed partial class FactRow : HBoxContainer
{
    public const float NameWidth = 86;
    internal static readonly Color Soft = new(0.68f, 0.73f, 0.8f);
    private readonly string _key;
    private readonly Label _name, _value, _of;
    private readonly Meter? _meter;
    private int _language = -1;

    /// <param name="key">Text of the name; the tip is the same with ".d".</param>
    public FactRow(Control parent, string key, bool meter = true)
    {
        _key = key;
        MouseFilter = MouseFilterEnum.Pass;
        AddThemeConstantOverride("separation", 0);
        parent.AddChild(this);
        _name = Hud.NewLabel(this, 14, Soft);
        _name.CustomMinimumSize = new Vector2(NameWidth, 0);
        if (meter) AddChild(_meter = new Meter());
        else AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        // the figures end at one edge and the bars at another, whatever they say
        var figures = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(98, 0), Alignment = AlignmentMode.End };
        figures.AddThemeConstantOverride("separation", 0);
        AddChild(figures);
        _value = Hud.NewLabel(figures, 16);
        _of = Hud.NewLabel(figures, 13, Soft);
    }

    /// <summary>The tip in place of the one that goes with the name.</summary>
    public string? About { get; set; }

    private void Say(string value, string of, Color? tone)
    {
        Visible = true;
        if (_language != Settings.Language)
        {
            _language = Settings.Language;
            _name.Text = L10n.T(_key);
            if (About is null) TooltipText = L10n.Tip(_key);
        }
        if (About is not null) TooltipText = $"{L10n.T(_key)}\n{About}";
        _value.Text = value;
        _of.Text = of;
        _value.AddThemeColorOverride("font_color", tone ?? Colors.White);
    }

    public void Show(string value, Color? tone = null, string of = "") => Say(value, of, tone);

    /// <inheritdoc cref="Meter.Set"/>
    public void Show(string value, float share, Color color, float limit = -1, int cells = 0, string of = "", Color? tone = null)
    {
        Say(value, of, tone);
        _meter?.Set(share, color, limit, cells);
    }
}

/// <summary>A line of the building card with a number for the player to set.</summary>
public sealed partial class SliderRow : HBoxContainer
{
    private readonly string _key;
    private readonly Label _name, _value;
    private readonly HSlider _slider;
    private int _language = -1;

    public event Action<int>? Changed;
    internal HSlider Slider => _slider;

    public SliderRow(Control parent, string key, int min, int max)
    {
        _key = key;
        MouseFilter = MouseFilterEnum.Pass;
        AddThemeConstantOverride("separation", 0);
        parent.AddChild(this);
        _name = Hud.NewLabel(this, 14, FactRow.Soft);
        _name.CustomMinimumSize = new Vector2(FactRow.NameWidth, 0);
        AddChild(_slider = new HSlider { MinValue = min, MaxValue = max, Step = 1, CustomMinimumSize = new Vector2(120, 24), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.None });
        _value = Hud.NewLabel(this, 16);
        _value.CustomMinimumSize = new Vector2(64, 0);
        _value.HorizontalAlignment = HorizontalAlignment.Right;
        _slider.ValueChanged += v => Changed?.Invoke((int)v);
    }

    public void Show(int value, string text)
    {
        Visible = true;
        if (_language != Settings.Language)
        {
            _language = Settings.Language;
            _name.Text = L10n.T(_key);
            TooltipText = _slider.TooltipText = L10n.Tip(_key);
        }
        _value.Text = text;
        _slider.SetValueNoSignal(value);
    }
}

/// <summary>A line of the building card that says how a whole falls into parts: a bar cut in proportion, and under it what each colour stands for.</summary>
public sealed partial class SplitRow : HBoxContainer
{
    private static readonly Color Grey = new(0.76f, 0.8f, 0.86f);

    /// <summary>The ways to travel, by <see cref="ShopMode"/>.</summary>
    public static readonly (string Icon, Color Tint, string Key)[] Ways =
    [
        ("car", Grey, "way.Car"), ("bus", Palette.Bus, "way.Bus"), ("metro", Domains.Look(Domain.Metro).tint, "way.Metro"), ("walk", Domains.Look(Domain.Parks).tint, "way.Walk"),
    ];
    /// <summary>The order on the card: those on foot first.</summary>
    private static readonly int[] WaysOrder = [(int)ShopMode.Walk, (int)ShopMode.Metro, (int)ShopMode.Bus, (int)ShopMode.Car];
    public static readonly (string Icon, Color Tint, string Key)[] Origins = [("zoneR", Palette.ZoneR, "from.city"), ("highway", Grey, "from.outside")];
    public static readonly (string Icon, Color Tint, string Key)[] Suppliers = [("zoneI", Palette.Industry(IndustryKind.Logistics), "from.park"), ("highway", Grey, "from.outside")];
    private static readonly Color Learn = new(0.72f, 0.6f, 1f);
    public static readonly (string Icon, Color Tint, string Key)[] Schools =
        [("people", Grey, "schooled.0"), ("school1", Learn.Lightened(0.45f), "schooled.1"), ("school2", Learn, "schooled.2"), ("university", Learn.Darkened(0.3f), "schooled.3")];

    private readonly string _key;
    private readonly (string Icon, Color Tint, string Key)[] _parts;
    private readonly int[] _order;
    private readonly Label _name;
    private readonly ColorRect[] _cut;
    private readonly Control[] _legend;
    private readonly Label[] _share;
    private (int Language, string Counts) _shown = (-1, "");

    public SplitRow(Control parent, string key, (string Icon, Color Tint, string Key)[] parts)
    {
        (_key, _parts) = (key, parts);
        _order = parts == Ways ? WaysOrder : [.. Enumerable.Range(0, parts.Length)];
        MouseFilter = MouseFilterEnum.Pass;
        AddThemeConstantOverride("separation", 0);
        parent.AddChild(this);
        _name = Hud.NewLabel(this, 14, FactRow.Soft);
        _name.CustomMinimumSize = new Vector2(FactRow.NameWidth, 0);
        _name.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 2);
        AddChild(col);
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_top", 6);
        col.AddChild(margin);
        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        bar.AddThemeConstantOverride("separation", 2);
        margin.AddChild(bar);
        var legend = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        legend.AddThemeConstantOverride("separation", 10);
        col.AddChild(legend);
        (_cut, _legend, _share) = (new ColorRect[parts.Length], new Control[parts.Length], new Label[parts.Length]);
        foreach (var i in _order)
        {
            bar.AddChild(_cut[i] = new ColorRect { Color = parts[i].Tint, CustomMinimumSize = new Vector2(3, 8), SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
            var box = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            box.AddThemeConstantOverride("separation", 4);
            legend.AddChild(_legend[i] = box);
            Hud.NewIcon(box, parts[i].Icon, 16, parts[i].Tint);
            _share[i] = Hud.NewLabel(box, 13);
        }
    }

    /// <summary>The share of each, in per cent: always a hundred in all, unless there is nobody.</summary>
    public static int[] Shares(int[] counts)
    {
        var all = Math.Max(1, counts.Sum());
        var shares = Array.ConvertAll(counts, n => n * 100 / all);
        // what is left goes to those who lost most by rounding down
        foreach (var i in Enumerable.Range(0, counts.Length).OrderByDescending(i => counts[i] * 100 % all).Take(counts.Sum() > 0 ? 100 - shares.Sum() : 0)) shares[i]++;
        return shares;
    }

    /// <summary>Hidden where there is nobody to tell apart. Parts with nobody are left out.</summary>
    /// <param name="unit">Text that goes with the numbers in the tip; null when only the shares mean something.</param>
    public void Show(int[]? counts, string? unit = "people.n")
    {
        Visible = counts is not null && counts.Sum() > 0;
        if (!Visible) return;
        var now = (Settings.Language, string.Join(',', counts!));
        if (now == _shown) return;
        _shown = now;
        _name.Text = L10n.T(_key);
        var shares = Shares(counts!);
        // two fit with their names, more only as pictures: the tip has the names
        var named = counts!.Count(n => n > 0) < 3;
        var tip = L10n.Tip(_key) + "\n";
        foreach (var i in _order)
        {
            _cut[i].Visible = _legend[i].Visible = i < counts!.Length && counts[i] > 0;
            if (!_cut[i].Visible) continue;
            _cut[i].SizeFlagsStretchRatio = Math.Max(1, shares[i]);
            var name = L10n.T(_parts[i].Key);
            _share[i].Text = named ? $"{name} {shares[i]}%" : $"{shares[i]}%";
            tip += $"\n{name} {shares[i]}%" + (unit is null ? "" : $"（{string.Format(L10n.T(unit), counts[i].ToString("#,0"))}）");
        }
        TooltipText = tip;
    }
}
