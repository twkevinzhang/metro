using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Covers the screen while time jumps: goes up first, then the jump starts, and it lifts on the city of that day.</summary>
public partial class JumpCurtain : Control
{
    /// <summary>Frames the new city gets to be drawn in before it is shown.</summary>
    private const int Settle = 4;
    private const float Fade = 0.25f;
    private readonly Main _main;
    private Label _from = null!, _to = null!;
    private ProgressBar _bar = null!;
    private long _goal;
    private bool _driven;
    private int _frames, _arrived;

    public JumpCurtain(Main main) => _main = main;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        ZIndex = 100;
        var back = new ColorRect { Color = new Color(0.06f, 0.09f, 0.14f), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(back);
        back.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var middle = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(middle);
        middle.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 28);
        middle.AddChild(col);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 28);
        col.AddChild(row);
        _from = Hud.NewLabel(row, 56, new Color(1, 1, 1, 0.45f));
        Hud.NewLabel(row, 44, new Color(1, 1, 1, 0.45f)).Text = "→";
        _to = Hud.NewLabel(row, 72);
        _bar = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(420, 10) };
        _bar.AddThemeStyleboxOverride("background", Round(new Color(1, 1, 1, 0.12f)));
        _bar.AddThemeStyleboxOverride("fill", Round(new Color(0.35f, 0.65f, 1f)));
        col.AddChild(_bar);
    }

    private static StyleBoxFlat Round(Color c) => new() { BgColor = c, CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 };

    /// <summary>From one moment to another: by day, or by the hour when it is the same day.</summary>
    /// <param name="driven">See <see cref="SimHost.SkipTo"/>.</param>
    public void Jump(long now, long goal, bool driven = false)
    {
        (int day, string time) a = Moment(now), b = Moment(goal);
        (_from.Text, _to.Text) = a.day == b.day ? (a.time, b.time) : (L10n.Date(a.day), L10n.Date(b.day));
        _bar.Value = 0;
        (_goal, _driven, _frames, _arrived) = (goal, driven, 0, 0);
        Modulate = Colors.White;
        Visible = true;
    }

    public static (int day, string time) Moment(long tick)
    {
        var minute = (long)(SimClock.StartCalendarSeconds / 60) + tick / SimClock.TicksPerGameMinute;
        return ((int)(minute / 1440) + 1, $"{minute / 60 % 24:00}:{minute % 60:00}");
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _frames++;
        if (_frames < 3) return;
        if (_frames == 3)
        {
            // nobody sees the city now, and the jump can use the time it takes to draw
            GetViewport().Disable3D = true;
            _main.Host.SkipTo(_goal, _driven);
        }
        if (_main.Host.SkipProgress is { } done)
        {
            _bar.Value = done;
            return;
        }
        _bar.Value = 1;
        GetViewport().Disable3D = false;
        if (++_arrived <= Settle) return;
        Modulate = Modulate with { A = Modulate.A - (float)delta / Fade };
        if (Modulate.A <= 0) Visible = false;
    }

    /// <summary>Nothing behind the curtain listens; Escape gets out wherever the jump has got to.</summary>
    public override void _Input(InputEvent e)
    {
        if (!Visible) return;
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) _main.Host.StopSkip();
        GetViewport().SetInputAsHandled();
    }
}
