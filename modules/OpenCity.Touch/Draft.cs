using OpenCity.Sim;

namespace OpenCity.Touch;

/// <summary>How a tool is used with a finger: look at things, pull out a range, point at a place, add stops one by one, pick up zones, choose a venue.</summary>
public enum Way { Look, Span, Spot, Stops, Lift, Venue }

/// <summary>What a finger that begins to drag has hold of: the map, land for something new, or an end of what is laid out.</summary>
public enum Grip { Map, Land, Start, End }

public enum Act { None, Look, Commit, AddStop, FinishLine, DropStop, LiftZones, DropZones, PickVenue, PutDown }

/// <summary>What is laid out on the map and waits for a yes. It only says what to do; whoever does it clears the draft once it worked.</summary>
public sealed class Draft
{
    private (Int2? Start, Int2? End) _before;
    /// <summary>The finger has touched the map since this drag began.</summary>
    private bool _landed;
    /// <summary>From the finger to the end it holds, so that nothing jumps when it is taken hold of.</summary>
    private Int2 _reach;

    public Way Way { get; private set; }
    public Int2? Start { get; private set; }
    public Int2? End { get; private set; }
    /// <summary>Taps do it all: nothing is laid out to be taken hold of.</summary>
    public bool TapsOnly => Way is Way.Look or Way.Stops or Way.Venue;
    /// <summary>The drag under way moves what is laid out; any other drag moves the map.</summary>
    public bool Held { get; private set; }

    public void Take(Way way)
    {
        Way = way;
        Clear();
    }

    public void Clear()
    {
        (Start, End) = (null, null);
        _before = default;
        _landed = Held = false;
    }

    public Act Tap(Int2? cell)
    {
        if (cell is null) return Act.None;
        End = cell;
        if (Way is Way.Span or Way.Lift) Start = cell;
        return Way switch
        {
            Way.Look => Act.Look,
            Way.Stops => Act.AddStop,
            Way.Venue => Act.PickVenue,
            _ => Act.None,
        };
    }

    public void DragStart(Int2? cell, Grip grip = Grip.Land)
    {
        _before = (Start, End);
        _reach = default;
        Held = grip != Grip.Map && !TapsOnly;
        if (!Held) return;
        _landed = grip != Grip.Land;
        if (grip == Grip.Land) (Start, End) = (null, null);
        // the other end stays where it is
        else if (grip == Grip.Start) (Start, End) = (End, Start);
        if (_landed && End is { } end && cell is { } at) _reach = new Int2(end.X - at.X, end.Y - at.Y);
        DragMove(cell);
    }

    public void DragMove(Int2? cell)
    {
        if (!Held || cell is not { } at) return;
        cell = new Int2(Math.Clamp(at.X + _reach.X, 0, Grid.Size - 1), Math.Clamp(at.Y + _reach.Y, 0, Grid.Size - 1));
        if (Way is Way.Span or Way.Lift) Start ??= cell;
        _landed = true;
        End = cell;
    }

    public Act DragEnd()
    {
        if (!Held) return Act.None;
        if (!_landed)
        {
            DragCancel();
            return Act.None;
        }
        Held = false;
        return Way == Way.Lift ? Act.LiftZones : Act.None;
    }

    /// <summary>Back to what was laid out before this drag.</summary>
    public void DragCancel()
    {
        if (Held) (Start, End) = _before;
        Held = false;
    }

    public Act Confirm(int stops) => Way switch
    {
        Way.Stops => stops >= 2 ? Act.FinishLine : Act.None,
        Way.Lift => End is null ? Act.None : Act.LiftZones,
        Way.Span or Way.Spot => End is null ? Act.None : Act.Commit,
        _ => Act.None,
    };

    /// <summary>One step back: the last stop or what is laid out, then the zones in hand, then the tool.</summary>
    public Act Cancel(int stops, bool holdingZones)
    {
        if (Way == Way.Stops && stops > 0) return Act.DropStop;
        var laidOut = End is not null && !TapsOnly;
        Clear();
        return laidOut ? Act.None : holdingZones ? Act.DropZones : Act.PutDown;
    }
}
