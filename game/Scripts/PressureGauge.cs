using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>How hard a service is pressed: what is asked of it against what it can give.</summary>
public readonly record struct Pressure(int Used, int Capacity)
{
    /// <summary>From 0, unused, to 1, all of it; more when more is asked for than there is.</summary>
    public float Share => Capacity > 0 ? Used / (float)Capacity : Used > 0 ? float.PositiveInfinity : 0;
}

/// <summary>A bar from green to red with a pointer over it, like the dial on a boiler. The pointer blinks once it is past the end.</summary>
public sealed partial class PressureGauge : Control
{
    /// <summary>The shares where yellow and red start.</summary>
    private const float Busy = 0.7f, Strained = 0.9f;
    private const float BarTop = 11, BarHeight = 10, Arrow = 7;
    private const int TextSize = 12;
    private float _share;
    private double _time;

    private bool Over => _share > 1;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(0, BarTop + BarHeight + 18);
        MouseFilter = MouseFilterEnum.Pass;
        SetProcess(false);
    }

    public void Show(Pressure pressure)
    {
        _share = pressure.Share;
        TooltipText = L10n.T("gauge.load");
        SetProcess(Over);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _time += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        // not laid out yet
        if (Size.X <= 2 * Arrow) return;
        float X(float share) => Size.X * Mathf.Clamp(share, 0, 1);
        void Zone(float from, float to, Color color) => DrawRect(new Rect2(X(from), BarTop, X(to) - X(from), BarHeight), color);
        Zone(0, Busy, Domains.Good);
        Zone(Busy, Strained, Domains.Mid);
        Zone(Strained, 1, Domains.Bad);

        var font = GetThemeDefaultFont();
        var pale = new Color(0.75f, 0.79f, 0.85f);
        foreach (var share in new[] { 0, Busy, Strained })
        {
            var text = $"{share * 100:0}%";
            var width = font.GetStringSize(text, fontSize: TextSize).X;
            DrawString(font, new Vector2(Mathf.Clamp(X(share) - width / 2, 0, Size.X - width), BarTop + BarHeight + 14), text, fontSize: TextSize, modulate: pale);
            if (share > 0) DrawLine(new Vector2(X(share), BarTop), new Vector2(X(share), BarTop + BarHeight), new Color(0, 0, 0, 0.6f), 1.5f);
        }

        if (Over && _time % 0.8 > 0.4) return;
        var at = Mathf.Clamp(X(_share), Arrow, Size.X - Arrow);
        DrawColoredPolygon([new(at - Arrow, 0), new(at + Arrow, 0), new(at, BarTop - 1)], Colors.White);
        DrawLine(new Vector2(at, BarTop - 1), new Vector2(at, BarTop + BarHeight), Colors.White, 2);
    }
}
