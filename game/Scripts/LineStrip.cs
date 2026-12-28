using Godot;

namespace OpenCity.Game;

/// <summary>
/// One line to choose in the metro and bus trays, drawn as on a network map: a dot for every stop, and at the end of the
/// one chosen, dashed, the stop that comes next. The line there is not yet is dashed all along.
/// </summary>
public sealed partial class LineStrip : Button
{
    private const float Thick = 5, Dot = 4.5f, Closest = 11;
    private static float BinWide => TouchMode.On ? 48 : 30;
    private const int TextSize = 14;
    private static readonly Color Ground = new(0.1f, 0.12f, 0.16f);
    private Color _color;
    private int _stops;
    private bool _loop, _fresh;
    private Button? _bin;
    private bool _armed;
    private float _pad = 15, _tail = 32, _round = 9;

    /// <summary>A line that runs, with so many stops.</summary>
    internal static LineStrip Of(Color color, int stops, bool loop) => new() { _color = color, _stops = stops, _loop = loop };

    /// <summary>Puts a bin at the end, there while the line is pointed at. A bus line goes at the second press; a metro line asks for itself.</summary>
    internal void Removable(bool twice, System.Action does)
    {
        _bin = new Button { FocusMode = FocusModeEnum.None, Visible = false, ExpandIcon = true, IconAlignment = HorizontalAlignment.Center, TooltipText = L10n.T(twice ? "link.delete" : "line.delete") };
        foreach (var state in new[] { "normal", "hover", "pressed", "focus" }) _bin.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        AddChild(_bin);
        _bin.SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide);
        _bin.OffsetLeft = -BinWide;
        (_bin.OffsetTop, _bin.OffsetBottom, _bin.OffsetRight) = (3, -3, -6);
        Arm(false);
        _bin.Pressed += () =>
        {
            if (twice && !_armed) Arm(true);
            else does();
        };
    }

    private void Arm(bool armed)
    {
        _armed = armed;
        _bin!.Icon = Icons.Texture("garbage", 32, armed ? Palette.Bad : Colors.White);
        _bin.SelfModulate = new Color(1, 1, 1, armed ? 1 : 0.7f);
    }

    /// <summary>Whether the pointer is on it or on its bin, which comes and goes with it. A finger cannot point: there it is the one chosen.</summary>
    internal bool Pointed()
    {
        var on = TouchMode.On ? ButtonPressed : IsHovered() || _bin is { Visible: true } && _bin.IsHovered();
        if (_bin is null || _bin.Visible == on) return on;
        _bin.Visible = on;
        if (!on && _armed) Arm(false);
        QueueRedraw();
        return on;
    }

    internal Vector2 BinPoint => _bin!.GetGlobalRect().GetCenter();

    /// <summary>The line that would be opened.</summary>
    internal static LineStrip Fresh() => new() { _fresh = true };

    public LineStrip()
    {
        ToggleMode = true;
        FocusMode = FocusModeEnum.None;
        CustomMinimumSize = new Vector2(148, 34);
        TouchMode.Fit(this);
        static StyleBoxFlat Face(Color ground) => new() { BgColor = ground, CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8 };
        var chosen = Face(new Color(0.3f, 0.6f, 1f, 0.28f));
        chosen.BorderColor = new Color(0.45f, 0.72f, 1f);
        chosen.SetBorderWidthAll(2);
        AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        AddThemeStyleboxOverride("disabled", new StyleBoxEmpty());
        AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        AddThemeStyleboxOverride("hover", Face(new Color(1, 1, 1, 0.13f)));
        AddThemeStyleboxOverride("pressed", chosen);
        AddThemeStyleboxOverride("hover_pressed", chosen);
    }

    /// <summary>Lower and shorter, for when there are many.</summary>
    internal void Squeeze()
    {
        CustomMinimumSize = TouchMode.AtLeast(126, 24);
        (_pad, _tail, _round) = (12, 24, 5.5f);
    }

    /// <summary>The colour the new line will have, and whether its first stop stands.</summary>
    internal void Begin(Color color, bool begun)
    {
        var stops = begun ? 1 : 0;
        if (_color == color && _stops == stops) return;
        (_color, _stops) = (color, stops);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var y = Size.Y / 2;
        // what reaches the end makes room for the bin
        var end = Size.X - _pad - (_bin is { Visible: true } && (_loop || ButtonPressed) ? BinWide - 8 : 0);
        float from = _pad, to = end - _tail;
        if (_fresh)
        {
            DrawDashedLine(new(from, y), new(to, y), _color, Thick, 7);
            Stop(new(from, y), _stops == 0);
            Stop(new(to, y), true);
            var plus = new Vector2(Size.X - _pad - 2, y);
            DrawLine(plus - new Vector2(6, 0), plus + new Vector2(6, 0), Colors.White, 2);
            DrawLine(plus - new Vector2(0, 6), plus + new Vector2(0, 6), Colors.White, 2);
        }
        else if (_loop) Ring(from, end, y);
        else
        {
            if (ButtonPressed)
            {
                DrawDashedLine(new(to, y), new(end, y), _color, Thick, 5);
                Stop(new(end, y), true);
            }
            DrawLine(new(from, y), new(to, y), _color, Thick);
            if ((_stops - 1) * Closest <= to - from)
                for (var i = 0; i < _stops; i++) Stop(new(Mathf.Lerp(from, to, i / (float)(_stops - 1)), y));
            else
            {
                Stop(new(from, y));
                Stop(new(to, y));
                Count(new((from + to) / 2, y), true);
            }
        }
    }

    /// <summary>A loop goes there along the top and back along the bottom; the next stop goes in somewhere on it.</summary>
    private void Ring(float from, float to, float y)
    {
        float a = from + _round, b = to - _round, straight = b - a, bend = Mathf.Pi * _round;
        Vector2 At(float s)
        {
            if (s < straight) return new(a + s, y - _round);
            s -= straight;
            if (s < bend) return new Vector2(b, y) + Vector2.Up.Rotated(s / _round) * _round;
            s -= bend;
            if (s < straight) return new(b - s, y + _round);
            return new Vector2(a, y) + Vector2.Down.Rotated((s - straight) / _round) * _round;
        }
        var around = 2 * (straight + bend);
        var way = new Vector2[65];
        for (var i = 0; i < way.Length; i++) way[i] = At(around * (i % 64) / 64);
        DrawPolyline(way, _color, Thick, true);
        if (_stops * Closest <= around)
            for (var i = 0; i < _stops; i++) Stop(At(around * i / _stops));
        else Count(new((from + to) / 2, y), false);
        if (ButtonPressed) Stop(At(straight + bend / 2), true);
    }

    private void Stop(Vector2 at, bool next = false)
    {
        DrawCircle(at, Dot + 1.5f, _color, antialiased: true);
        DrawCircle(at, Dot - 0.5f, next ? Ground : Colors.White, antialiased: true);
    }

    /// <summary>Too many stops to tell apart are told by their number.</summary>
    private void Count(Vector2 at, bool onLine)
    {
        var font = GetThemeDefaultFont();
        var text = _stops.ToString();
        var size = font.GetStringSize(text, fontSize: TextSize);
        if (onLine) DrawRect(new Rect2(at.X - size.X / 2 - 4, at.Y - Thick / 2 - 1, size.X + 8, Thick + 2), Ground);
        DrawString(font, new Vector2(at.X - size.X / 2, at.Y + (font.GetAscent(TextSize) - font.GetDescent(TextSize)) / 2), text, fontSize: TextSize);
    }
}
