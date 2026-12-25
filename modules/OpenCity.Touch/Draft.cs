using OpenCity.Sim;

namespace OpenCity.Touch;

/// <summary>How a tool is used with a finger: look at things, pull out a range, point at a place, add stops one by one, pick up zones, choose a venue.</summary>
public enum Way { Look, Span, Spot, Stops, Lift, Venue }

public enum Act { None, Look, Commit, AddStop, FinishLine, DropStop, LiftZones, DropZones, PickVenue, PutDown }

/// <summary>What is laid out on the map and waits for a yes. It only says what to do; whoever does it clears the draft once it worked.</summary>
public sealed class Draft
{
    private (Int2? Start, Int2? End) _before;
    /// <summary>The finger has touched the map since this drag began.</summary>
    private bool _landed;

    public Way Way { get; private set; }
    public Int2? Start { get; private set; }
    public Int2? End { get; private set; }
    /// <summary>There is nothing to pull out: one finger moves the map.</summary>
    public bool PansOnDrag => Way is Way.Look or Way.Stops or Way.Venue;

    public void Take(Way way)
    {
        Way = way;
        Clear();
    }

    public void Clear()
    {
        (Start, End) = (null, null);
        _before = default;
        _landed = false;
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
            Way.Lift => Act.LiftZones,
            _ => Act.None,
        };
    }

    public void DragStart(Int2? cell)
    {
        _before = (Start, End);
        _landed = false;
        (Start, End) = (null, null);
        DragMove(cell);
    }

    public void DragMove(Int2? cell)
    {
        if (cell is null) return;
        if (Way is Way.Span or Way.Lift) Start ??= cell;
        _landed = true;
        End = cell;
    }

    public Act DragEnd()
    {
        if (!_landed)
        {
            DragCancel();
            return Act.None;
        }
        return Way == Way.Lift ? Act.LiftZones : Act.None;
    }

    /// <summary>Back to what was laid out before this drag.</summary>
    public void DragCancel() => (Start, End) = _before;

    public Act Confirm(int stops) => Way switch
    {
        Way.Stops => stops >= 2 ? Act.FinishLine : Act.None,
        Way.Span or Way.Spot => End is null ? Act.None : Act.Commit,
        _ => Act.None,
    };

    /// <summary>One step back: the last stop or what is laid out, then the zones in hand, then the tool.</summary>
    public Act Cancel(int stops, bool holdingZones)
    {
        if (Way == Way.Stops && stops > 0) return Act.DropStop;
        var laidOut = End is not null && !PansOnDrag;
        Clear();
        return laidOut ? Act.None : holdingZones ? Act.DropZones : Act.PutDown;
    }
}
