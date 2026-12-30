using System;
using System.Collections.Generic;
using Godot;
using OpenCity.Touch;

namespace OpenCity.Game;

/// <summary>Hands the fingers on the screen to the camera or the tool. Buttons and panels hear of them as they always do, as a mouse.</summary>
public partial class TouchInput : Node
{
    private readonly GestureReader _reader = new(TouchMode.Slop);
    private readonly List<Gesture> _seen = [];
    /// <summary>Fingers that came down on a panel or a button: they mean nothing to the map, wherever they go.</summary>
    private readonly HashSet<int> _elsewhere = [];
    /// <summary>The finger that lies still on a panel, and for how long.</summary>
    private (int Finger, Vector2 At, double Seconds)? _still;
    private const double Hold = 0.5;
    /// <summary>How long the one finger on the map has not moved.</summary>
    private double _rested;
    /// <summary>The map under the finger: where it is, how far it went since the last frame and how fast it goes.</summary>
    private Vector2 _panAt, _panned, _speed;
    /// <summary>The map turns further than the fingers, so that once round is not a contortion.</summary>
    private const float TurnGain = 1.6f;
    private Main _main = null!;

    public override void _Ready() => _main = GetParent<Main>();

    /// <summary>Every finger is off the screen, whatever we were told: the game was put aside, or the city was gone for a while.</summary>
    public void Reset()
    {
        _elsewhere.Clear();
        _still = null;
        _main.Unexplain(false);
        _reader.Reset(_seen);
        Act();
    }

    public override void _Input(InputEvent e)
    {
        switch (e)
        {
            case InputEventScreenTouch { Canceled: true }:
                Reset();
                break;
            // Android presses a finger that lies still a second time
            case InputEventScreenTouch { Pressed: true } t when _still is { } s ? s.Finger == t.Index && s.At.DistanceTo(t.Position) <= TouchMode.Slop
                : _reader.Resting is { } r && !_elsewhere.Contains(t.Index) && At(r).DistanceTo(t.Position) <= TouchMode.Slop:
                return;
            case InputEventScreenTouch { Pressed: true } t:
                _elsewhere.Remove(t.Index);
                _rested = 0;
                _main.Rig.Stop();
                _main.Unexplain(true);
                _still = null;
                if (_main.Asking || _main.Covered || _main.PanelAt(t.Position))
                {
                    if (_elsewhere.Count == 0) _still = (t.Index, t.Position, 0);
                    _elsewhere.Add(t.Index);
                }
                else _reader.Down(t.Index, At(t.Position), _seen);
                break;
            case InputEventScreenTouch t:
                if (_still?.Finger == t.Index) _still = null;
                _main.Unexplain(false);
                if (!_elsewhere.Remove(t.Index)) _reader.Up(t.Index, At(t.Position), _seen);
                break;
            case InputEventScreenDrag d when _still is { } s && s.Finger == d.Index:
                if (s.At.DistanceTo(d.Position) > TouchMode.Slop) _still = null;
                break;
            case InputEventScreenDrag d when !_elsewhere.Contains(d.Index):
                _reader.Move(d.Index, At(d.Position), _seen);
                break;
            default:
                return;
        }
        Act();
    }

    private static Point At(Vector2 v) => new(v.X, v.Y);
    private static Vector2 At(Point p) => new(p.X, p.Y);

    private void Act()
    {
        var (rig, tools) = (_main.Rig, _main.Tools);
        foreach (var g in _seen)
        {
            var at = At(g.At);
            switch (g.Kind)
            {
                case GestureKind.View:
                    rig.ZoomBy(g.Zoom);
                    rig.TurnBy(g.Turn * TurnGain);
                    rig.Snap();
                    tools.LookAway();
                    break;
                case GestureKind.Tilt:
                    rig.TiltBy(g.At.Y - g.From.Y);
                    tools.LookAway();
                    break;
                case GestureKind.Tap:
                    tools.Tap(at);
                    break;
                case GestureKind.DragStart:
                    tools.Draft.DragStart(tools.CellAt(at), tools.GripAt(at));
                    _panned = _speed = default;
                    break;
                case GestureKind.DragMove when !tools.Draft.Held:
                    rig.Hold(At(g.From), at);
                    (_panAt, _panned) = (at, _panned + at - At(g.From));
                    tools.LookAway();
                    break;
                case GestureKind.DragEnd when !tools.Draft.Held:
                    rig.Glide(_panAt, _speed);
                    break;
                case GestureKind.DragMove:
                    tools.Draft.DragMove(tools.CellAt(at));
                    break;
                case GestureKind.DragEnd:
                    tools.Do(tools.Draft.DragEnd());
                    break;
                case GestureKind.DragCancel:
                    tools.Draft.DragCancel();
                    break;
            }
        }
        _seen.Clear();
    }

    /// <summary>A range pulled to the border of the screen moves the map along, so it can grow longer than the screen shows.</summary>
    public override void _Process(double delta)
    {
        // behind the curtain nobody hears a finger being lifted
        if (_main.Host.SkipProgress is not null) Reset();
        if (_still is { } still)
        {
            _still = still with { Seconds = still.Seconds + delta };
            if (still.Seconds + delta >= Hold)
            {
                _still = null;
                _main.Explain(still.At);
            }
        }
        if (_reader.Resting is { } rest && (_rested += delta) >= Hold && _rested - delta < Hold && _main.Tools.PickUp(At(rest)))
        {
            _reader.Hold(_seen);
            Act();
        }
        _speed = _speed.Lerp(_panned / (float)Math.Max(delta, 1e-3), 1 - Mathf.Exp(-(float)delta * 25));
        _panned = default;
        if (!_main.Tools.Draft.Held || _reader.Dragging is not { } finger || _main.Tools.Draft.Way is not (Way.Span or Way.Lift)) return;
        var at = At(finger);
        var end = GetViewport().GetVisibleRect().Size - new Vector2(TouchMode.Edge, TouchMode.Edge);
        var right = at.X < TouchMode.Edge ? -1 : at.X > end.X ? 1 : 0;
        var up = at.Y < TouchMode.Edge ? 1 : at.Y > end.Y ? -1 : 0;
        if (right == 0 && up == 0) return;
        _main.Rig.Drift(right, up, (float)delta);
        _main.Tools.Draft.DragMove(_main.Tools.CellAt(at));
    }
}
