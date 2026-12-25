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
    private Main _main = null!;

    public override void _Ready() => _main = GetParent<Main>();

    /// <summary>Every finger is off the screen, whatever we were told: the game was put aside, or the city was gone for a while.</summary>
    public void Reset()
    {
        _elsewhere.Clear();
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
            case InputEventScreenTouch { Pressed: true } t:
                _elsewhere.Remove(t.Index);
                if (_main.Asking || _main.PanelAt(t.Position)) _elsewhere.Add(t.Index);
                else _reader.Down(t.Index, At(t.Position), _seen);
                break;
            case InputEventScreenTouch t:
                if (!_elsewhere.Remove(t.Index)) _reader.Up(t.Index, At(t.Position), _seen);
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
                    rig.Hold(At(g.From), at, g.Zoom, g.Turn);
                    tools.LookAway();
                    break;
                case GestureKind.Tap:
                    tools.Tap(at);
                    break;
                case GestureKind.DragMove when tools.Draft.PansOnDrag:
                    rig.Hold(At(g.From), at);
                    tools.LookAway();
                    break;
                case var _ when tools.Draft.PansOnDrag:
                    break;
                case GestureKind.DragStart:
                    tools.Draft.DragStart(tools.CellAt(at));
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
        if (_reader.Dragging is not { } finger || _main.Tools.Draft.Way is not (Way.Span or Way.Lift)) return;
        var at = At(finger);
        var end = GetViewport().GetVisibleRect().Size - new Vector2(TouchMode.Edge, TouchMode.Edge);
        var right = at.X < TouchMode.Edge ? -1 : at.X > end.X ? 1 : 0;
        var up = at.Y < TouchMode.Edge ? 1 : at.Y > end.Y ? -1 : 0;
        if (right == 0 && up == 0) return;
        _main.Rig.Drift(right, up, (float)delta);
        _main.Tools.Draft.DragMove(_main.Tools.CellAt(at));
    }
}
