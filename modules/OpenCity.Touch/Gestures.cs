namespace OpenCity.Touch;

public readonly record struct Point(float X, float Y);

public enum GestureKind { Tap, DragStart, DragMove, DragEnd, DragCancel, View, Tilt }

/// <param name="At">Where the finger is; for a view or tilt gesture the middle between the two.</param>
/// <param name="From">Where that was before.</param>
/// <param name="Zoom">How much the two fingers moved apart, as a ratio.</param>
/// <param name="Turn">How far they turned around each other, in radians, clockwise on the screen.</param>
public readonly record struct Gesture(GestureKind Kind, Point At, Point From, float Zoom = 1, float Turn = 0);

/// <summary>
/// Tells taps, drags and two-finger camera gestures apart. Two fingers that go up or down side by side tilt; anything else they do moves,
/// zooms and turns. Which of the two it is shows once they have gone past the slop, and holds until they are lifted. A finger lost on the way never leaves anything stuck.
/// </summary>
/// <param name="slop">How far a finger may stray and still be a tap.</param>
public sealed class GestureReader(float slop)
{
    private enum State { Idle, Pressed, Dragging, Pairing, Viewing, Tilting, Leaving }

    private readonly Dictionary<int, Point> _down = [];
    private State _state;
    private int _first, _second;
    private Point _pressed;
    /// <summary>Where the two fingers were when the second came down.</summary>
    private (Point A, Point B) _pair;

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
                (_state, _second, _pair) = (State.Pairing, finger, (_down[_first], at));
                break;
        }
    }

    public void Move(int finger, Point at, List<Gesture> into)
    {
        if (!_down.TryGetValue(finger, out var from)) return;
        var (a, b) = _state is State.Viewing or State.Tilting ? (_down[_first], _down[_second]) : default;
        _down[finger] = at;
        if (_state == State.Pairing)
        {
            // what they did meanwhile is made up for in one go
            (a, b) = _pair;
            _state = Meant();
        }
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
            case State.Tilting when finger == _first || finger == _second:
                into.Add(new(GestureKind.Tilt, Middle(_down[_first], _down[_second]), Middle(a, b)));
                break;
        }
    }

    /// <summary>What the two fingers turn out to be doing, or that it cannot be told yet.</summary>
    private State Meant()
    {
        var (a, b) = (Way(_pair.A, _down[_first]), Way(_pair.B, _down[_second]));
        bool goneA = Size(a) >= slop, goneB = Size(b) >= slop;
        if (goneA && !Upright(a) || goneB && !Upright(b)) return State.Viewing;
        if (goneA && goneB) return a.Y > 0 == b.Y > 0 ? State.Tilting : State.Viewing;
        // one finger stays where it is while the other goes: a pinch or a twist around it
        return Math.Max(Size(a), Size(b)) >= 3 * slop ? State.Viewing : State.Pairing;
    }

    private static Point Way(Point from, Point to) => new(to.X - from.X, to.Y - from.Y);
    private static float Size(Point way) => Apart(default, way);
    private static bool Upright(Point way) => MathF.Abs(way.Y) >= 2 * MathF.Abs(way.X);

    public void Up(int finger, Point at, List<Gesture> into)
    {
        if (!_down.TryGetValue(finger, out var from)) return;
        _down.Remove(finger);
        if (_state == State.Pressed) into.Add(new(GestureKind.Tap, _pressed, _pressed));
        else if (_state == State.Dragging) into.Add(new(GestureKind.DragEnd, at, from));
        if (_state is not (State.Pairing or State.Viewing or State.Tilting) || finger == _first || finger == _second) _state = State.Leaving;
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
