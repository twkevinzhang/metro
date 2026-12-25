namespace OpenCity.Touch;

public readonly record struct Point(float X, float Y);

public enum GestureKind { Tap, DragStart, DragMove, DragEnd, DragCancel, View }

/// <param name="At">Where the finger is; for a view gesture the middle between the two.</param>
/// <param name="From">Where that was before.</param>
/// <param name="Zoom">How much the two fingers moved apart, as a ratio.</param>
/// <param name="Turn">How far they turned around each other, in radians, clockwise on the screen.</param>
public readonly record struct Gesture(GestureKind Kind, Point At, Point From, float Zoom = 1, float Turn = 0);

/// <summary>Tells taps, drags and two-finger camera gestures apart. A finger lost on the way never leaves anything stuck.</summary>
/// <param name="slop">How far a finger may stray and still be a tap.</param>
public sealed class GestureReader(float slop)
{
    private enum State { Idle, Pressed, Dragging, Viewing, Leaving }

    private readonly Dictionary<int, Point> _down = [];
    private State _state;
    private int _first, _second;
    private Point _pressed;

    /// <summary>Where the one finger that drags is now.</summary>
    public Point? Dragging => _state == State.Dragging ? _down[_first] : null;

    public void Down(int finger, Point at, List<Gesture> into)
    {
        // the finger was lifted where nobody told us
        if (_down.ContainsKey(finger)) Reset(into);
        _down[finger] = at;
        switch (_state)
        {
            case State.Idle:
                (_state, _first, _pressed) = (State.Pressed, finger, at);
                break;
            case State.Pressed or State.Dragging:
                if (_state == State.Dragging) into.Add(new(GestureKind.DragCancel, _down[_first], _down[_first]));
                (_state, _second) = (State.Viewing, finger);
                break;
        }
    }

    public void Move(int finger, Point at, List<Gesture> into)
    {
        if (!_down.TryGetValue(finger, out var from)) return;
        var (a, b) = _state == State.Viewing ? (_down[_first], _down[_second]) : default;
        _down[finger] = at;
        switch (_state)
        {
            case State.Pressed when Apart(_pressed, at) > slop:
                _state = State.Dragging;
                into.Add(new(GestureKind.DragStart, _pressed, _pressed));
                into.Add(new(GestureKind.DragMove, at, _pressed));
                break;
            case State.Dragging:
                into.Add(new(GestureKind.DragMove, at, from));
                break;
            case State.Viewing when finger == _first || finger == _second:
                var (c, d) = (_down[_first], _down[_second]);
                float before = Apart(a, b), after = Apart(c, d);
                // fingers on one spot have neither a spread nor a direction
                var both = before > 1 && after > 1;
                into.Add(new(GestureKind.View, Middle(c, d), Middle(a, b), both ? after / before : 1,
                    both ? MathF.IEEERemainder(Angle(c, d) - Angle(a, b), MathF.Tau) : 0));
                break;
        }
    }

    public void Up(int finger, Point at, List<Gesture> into)
    {
        if (!_down.TryGetValue(finger, out var from)) return;
        _down.Remove(finger);
        if (_state == State.Pressed) into.Add(new(GestureKind.Tap, _pressed, _pressed));
        else if (_state == State.Dragging) into.Add(new(GestureKind.DragEnd, at, from));
        if (_state != State.Viewing || finger == _first || finger == _second) _state = State.Leaving;
        if (_down.Count == 0) _state = State.Idle;
    }

    public void Reset(List<Gesture> into)
    {
        if (Dragging is { } at) into.Add(new(GestureKind.DragCancel, at, at));
        _down.Clear();
        _state = State.Idle;
    }

    private static float Apart(Point a, Point b) => MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
    private static float Angle(Point a, Point b) => MathF.Atan2(b.Y - a.Y, b.X - a.X);
    private static Point Middle(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
}
