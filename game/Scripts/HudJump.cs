using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The panel beside the clock: pick a moment ahead, and behind a curtain the city goes there.</summary>
public partial class Hud
{
    private PanelContainer _jump = null!;
    private HBoxContainer _jumpPick = null!;
    private HSlider _jumpTo = null!;
    private Label _jumpName = null!, _jumpWhen = null!;
    private Button _jumpGo = null!;
    private JumpCurtain _curtain = null!;
    private CheckBox _allowJump = null!;
    /// <summary>The moment chosen, by name: where it lies on the slider shifts as time goes by.</summary>
    private string _jumpKey = TimeJump.Morning;

    private void BuildJump(Control root)
    {
        _jump = NewPanel(root, 0.85f);
        _jump.Visible = false;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        _jump.AddChild(col);

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 12);
        col.AddChild(head);
        _jumpName = NewLabel(head, 17);
        _jumpName.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _jumpWhen = NewLabel(head, 15, new Color(0.75f, 0.82f, 0.92f));
        var close = NewButton(head, "cross", null, 14);
        close.Pressed += () => _jump.Visible = false;
        Tip(close, "close");

        _jumpPick = new HBoxContainer();
        _jumpPick.AddThemeConstantOverride("separation", 10);
        col.AddChild(_jumpPick);
        _jumpTo = new HSlider { MinValue = 0, Step = 1, TickCount = 2, TicksOnBorders = true, CustomMinimumSize = new Vector2(260, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
        _jumpPick.AddChild(TouchMode.Fit(_jumpTo));
        _jumpTo.ValueChanged += v => _jumpKey = TimeJump.Stops(_jumpTick)[(int)v].Key;
        _jumpGo = NewButton(_jumpPick, "play3", px: 16);
        _jumpGo.Pressed += () =>
        {
            _jump.Visible = false;
            _curtain.Jump(_jumpTick, TimeJump.Stops(_jumpTick).Find(s => s.Key == _jumpKey).Tick);
        };
        Tip(_jumpGo, "jump.go");
        Tip(_jumpTo, "jump.when");
        Tip(_jumpWhen, "jump.when");
    }

    private void BuildCurtain(Control root)
    {
        _curtain = new JumpCurtain(_main);
        root.AddChild(_curtain);
    }

    private long _jumpTick, _jumpGoal;

    private void RefreshJump(HudData d)
    {
        _jumpTick = d.Tick;
        if (!_jump.Visible) return;
        var stops = TimeJump.Stops(d.Tick);
        var at = stops.FindIndex(s => s.Key == _jumpKey);
        if (at < 0) at = stops.FindIndex(s => s.Key == TimeJump.Morning);
        (_jumpKey, _jumpGoal) = stops[at];
        _jumpTo.MaxValue = stops.Count - 1;
        _jumpTo.TickCount = stops.Count;
        _jumpTo.SetValueNoSignal(at);
        _jumpName.Text = L10n.T("jump." + _jumpKey);
        var (day, time) = JumpCurtain.Moment(_jumpGoal);
        _jumpWhen.Text = $"{L10n.Date(day)} {L10n.Weekday(day)}  {time}";
    }

    /// <summary>For the automated playtest.</summary>
    internal void ShowJump(bool on = true) => _jump.Visible = on;
    internal bool JumpOpen => _jump.Visible;
    internal bool Jumping => _curtain.Visible;
    internal void JumpTo(long now, long goal) => _curtain.Jump(now, goal);
    internal Vector2 JumpGoPoint => _jumpGo.GetGlobalRect().GetCenter();
    internal Vector2 AllowJumpPoint => _allowJump.GetGlobalRect().GetCenter();
    internal Vector2 JumpSliderPoint(float t) => _jumpTo.GetGlobalRect() is var r ? new Vector2(r.Position.X + r.Size.X * t, r.Position.Y + r.Size.Y / 2) : default;
}
