using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The panel beside the clock: pick a moment ahead, and the city lives through the time up to it at full speed.</summary>
public partial class Hud
{
    private PanelContainer _jump = null!;
    private HBoxContainer _jumpPick = null!, _jumpRun = null!;
    private HSlider _jumpTo = null!;
    private Label _jumpName = null!, _jumpWhen = null!;
    private ProgressBar _jumpDone = null!;
    private Button _jumpGo = null!, _jumpStop = null!;
    private CheckBox _allowJump = null!;
    /// <summary>The moment chosen, by name: where it lies on the slider shifts as time goes by.</summary>
    private string _jumpKey = TimeJump.Morning;

    private void BuildJump(Control root)
    {
        _jump = NewPanel(root, 0.92f);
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

        _jumpPick = new HBoxContainer();
        _jumpPick.AddThemeConstantOverride("separation", 10);
        col.AddChild(_jumpPick);
        _jumpTo = new HSlider { MinValue = 0, Step = 1, TickCount = 2, TicksOnBorders = true, CustomMinimumSize = new Vector2(260, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
        _jumpPick.AddChild(_jumpTo);
        _jumpTo.ValueChanged += v => _jumpKey = TimeJump.Stops(_jumpTick)[(int)v].Key;
        _jumpGo = NewButton(_jumpPick, "play3", px: 16);
        _jumpGo.Pressed += () => _main.Host.SkipTo(TimeJump.Stops(_jumpTick).Find(s => s.Key == _jumpKey).Tick);
        Tip(_jumpGo, "jump.go");

        _jumpRun = new HBoxContainer { Visible = false };
        _jumpRun.AddThemeConstantOverride("separation", 10);
        col.AddChild(_jumpRun);
        _jumpDone = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(260, 10), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        _jumpDone.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.12f), CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 });
        _jumpDone.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.35f, 0.65f, 1f), CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5 });
        _jumpRun.AddChild(_jumpDone);
        _jumpStop = NewButton(_jumpRun, "cross", px: 16);
        _jumpStop.Pressed += () => _main.Host.StopSkip();
        Tip(_jumpStop, "jump.stop");
    }

    private long _jumpTick, _jumpGoal;

    private void RefreshJump(HudData d)
    {
        _jumpTick = d.Tick;
        var done = _main.Host.SkipProgress;
        if (done is not null) _jump.Visible = true;
        if (!_jump.Visible) return;
        var running = done is not null;
        // arrived: the panel has done its work
        if (_jumpRun.Visible && !running) _jump.Visible = false;
        _jumpPick.Visible = !running;
        _jumpRun.Visible = running;
        _jumpDone.Value = done ?? 0;
        if (!running)
        {
            var stops = TimeJump.Stops(d.Tick);
            var at = stops.FindIndex(s => s.Key == _jumpKey);
            if (at < 0) at = stops.FindIndex(s => s.Key == TimeJump.Morning);
            (_jumpKey, _jumpGoal) = stops[at];
            _jumpTo.MaxValue = stops.Count - 1;
            _jumpTo.TickCount = stops.Count;
            _jumpTo.SetValueNoSignal(at);
        }
        _jumpName.Text = L10n.T("jump." + _jumpKey);
        var minute = (long)(SimClock.StartCalendarSeconds / 60) + _jumpGoal / SimClock.TicksPerGameMinute;
        _jumpWhen.Text = $"{minute / 1440 + 1}  {minute / 60 % 24:00}:{minute % 60:00}";
    }

    /// <summary>For the automated playtest.</summary>
    internal bool JumpOpen => _jump.Visible;
    internal Vector2 JumpGoPoint => _jumpGo.GetGlobalRect().GetCenter();
    internal Vector2 AllowJumpPoint => _allowJump.GetGlobalRect().GetCenter();
    internal Vector2 JumpSliderPoint(float t) => _jumpTo.GetGlobalRect() is var r ? new Vector2(r.Position.X + r.Size.X * t, r.Position.Y + r.Size.Y / 2) : default;
}
