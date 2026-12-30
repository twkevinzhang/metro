namespace OpenCity.Touch;

public readonly record struct Point(float X, float Y);

public enum GestureKind { Tap, DragStart, DragMove, DragEnd, DragCancel, View, Tilt }

/// <param name="At">Where the finger is; for a view or tilt gesture the middle between the two.</param>
/// <param name="From">Where that was before.</param>
/// <param name="Zoom">How much the two fingers moved apart, as a ratio.</param>
/// <param name="Turn">How far they turned around each other, in radians, clockwise on the screen.</param>
public readonly record struct Gesture(GestureKind Kind, Point At, Point From, float Zoom = 1, float Turn = 0);

/// <summary>
/// Tells taps, drags and two-finger camera gestures apart. Two fingers that go up or down together tilt; anything else they do
/// zooms and turns. They are looked at anew every bit of the way, as
/// fingers that are about to turn often go along together at first. A finger lost on the way never leaves anything stuck.
/// </summary>
/// <param name="slop">How far a finger may stray and still be a tap.</param>
public sealed class GestureReader(float slop)
{
    private enum State { Idle, Pressed, Dragging, Pairing, Viewing, Tilting, Leaving }

    private readonly Dictionary<int, Point> _down = [];
    private State _state;
    private int _first, _second;
    private Point _pressed;
    /// <summary>Where the two fingers were when they were last looked at.</summary>
    private (Point A, Point B) _pair;
    /// <summary>Which of the two have been heard of since: they are told of one after the other.</summary>
    private (bool A, bool B) _heard;

    /// <summary>Where the one finger that drags is now.</summary>
    public Point? Dragging => _state == State.Dragging ? _down[_first] : null;

    /// <summary>Where the one finger lies that has neither moved nor been lifted yet.</summary>
    public Point? Resting => _state == State.Pressed ? _pressed : null;

    /// <summary>The finger has rested long enough to have taken hold of something: it drags from here on.</summary>
    public void Hold(List<Gesture> into)
    {
        if (_state != State.Pressed) return;
        _state = State.Dragging;
        into.Add(new(GestureKind.DragStart, _pressed, _pressed));
    }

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
                (_state, _second, _pair, _heard) = (State.Pairing, finger, (_down[_first], at), default);
                break;
        }
    }

    public void Move(int finger, Point at, List<Gesture> into)
    {
        if (!_down.TryGetValue(finger, out var from)) return;
        var (a, b) = _state is State.Viewing or State.Tilting ? (_down[_first], _down[_second]) : default;
        if ((_state is State.Viewing or State.Tilting) && (finger == _first ? _heard.A : finger == _second && _heard.B))
        {
            _heard = default;
            if (Math.Max(Apart(_pair.A, a), Apart(_pair.B, b)) >= slop)
            {
                _state = Meant();
                _pair = (a, b);
            }
        }
        if (finger == _first) _heard.A = true;
        if (finger == _second) _heard.B = true;
        _down[finger] = at;
        if (_state == State.Pairing)
        {
            // what they did meanwhile is made up for in one go
            (a, b) = _pair;
            _state = Meant();
            if (_state != State.Pairing) _pair = (_down[_first], _down[_second]);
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

    /// <summary>What the two fingers have been doing since they were last looked at, or that it cannot be told yet.</summary>
    private State Meant()
    {
        var (a, b) = (Way(_pair.A, _down[_first]), Way(_pair.B, _down[_second]));
        var (c, d) = (_down[_first], _down[_second]);
        float most = Math.Max(Size(a), Size(b)), up = Math.Abs(a.Y + b.Y) / 2, side = Math.Abs(a.X + b.X) / 2;
        if (most < slop) return State.Pairing;
        // a finger that lags far behind the other makes it a turn; slanting still counts as up or down
        var along = a.Y * b.Y > 0 && 3 * Math.Min(Math.Abs(a.Y), Math.Abs(b.Y)) >= Math.Max(Math.Abs(a.Y), Math.Abs(b.Y));
        if (along && 3 * up >= 2 * side && up >= Math.Abs(Apart(c, d) - Apart(_pair.A, _pair.B)) / 2) return State.Tilting;
        // the other finger may only be late
        var late = Math.Min(Size(a), Size(b)) < slop / 3 && 3 * up >= 2 * side;
        return _state == State.Pairing && late && most < 3 * slop ? State.Pairing : State.Viewing;
    }

    private static Point Way(Point from, Point to) => new(to.X - from.X, to.Y - from.Y);
    private static float Size(Point way) => Apart(default, way);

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
