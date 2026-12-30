using Godot;
using OpenCity.Sim;
using OpenCity.Touch;

namespace OpenCity.Game;

/// <summary>The tools in the hands of someone without a mouse: what is pointed at stays laid out until it is confirmed.</summary>
public partial class ToolController
{
    public Draft Draft { get; } = new();

    /// <summary>How a tool is used with a finger. Copying starts by picking zones up; once they are in hand it is a <see cref="Way.Spot"/>.</summary>
    public static Way WayOf(Tool t) => t switch
    {
        Tool.Inspect => Way.Look,
        Tool.Bulldoze or Tool.BusLane or Tool.Walkway or Tool.ZoneR or Tool.ZoneC => Way.Span,
        Tool.MetroLine or Tool.BusLine => Way.Stops,
        Tool.CopyZones => Way.Lift,
        Tool.Event => Way.Venue,
        _ => IsRoad(t) || Kind(t) != IndustryKind.None ? Way.Span : Way.Spot,
    };

    internal Int2? CellAt(Vector2 screen) => CellUnder(screen);

    internal void Tap(Vector2 at) => Do(Draft.Tap(CellUnder(at)));

    /// <summary>
    /// What a finger that begins to drag here has hold of. What is laid out is taken where it lies, and a road is drawn on from a
    /// road that stands; everywhere else it is the map.
    /// </summary>
    internal Grip GripAt(Vector2 at)
    {
        if (Draft.TapsOnly) return Grip.Map;
        var under = CellUnder(at);
        if (Draft.End is { } end)
        {
            if (Reaches(at, end) || Draft.Way == Way.Spot && under is { } on && _laid.Contains(on)) return Grip.End;
            if (Draft.Start is { } start && Reaches(at, start)) return Grip.Start;
        }
        if (under is not { } c || !IsRoad(Tool) && Tool is not (Tool.BusLane or Tool.Walkway)) return Grip.Map;
        var road = false;
        _main.Host.ReadLocked(w => road = w.Roads.IsRoad(c) || Raised && w.Roads.IsCovered(Grid.Index(c)));
        return road ? Grip.Land : Grip.Map;
    }

    private bool Reaches(Vector2 at, Int2 cell)
    {
        var p = new Vector3((cell.X + 0.5f) * Grid.CellMeters, IsRoad(Tool) && Raised ? Interchange.DeckHeight : 0, (cell.Y + 0.5f) * Grid.CellMeters);
        var camera = _main.Rig.Camera;
        return !camera.IsPositionBehind(p) && camera.UnprojectPosition(p).DistanceTo(at) <= TouchMode.Finger;
    }

    /// <summary>With nothing in hand, a building pressed long enough is picked up to be moved.</summary>
    internal bool PickUp(Vector2 at)
    {
        if (Tool != Tool.Inspect || CellUnder(at) is not { } c) return false;
        Building? found = null;
        _main.Host.ReadLocked(w => found = w.BuildingOn(c) is { } b && w.CanPickUp(b.Id) ? b : null);
        if (found is null) return false;
        StartMove(found.Id);
        Draft.Tap(found.Cell);
        Follow();
        UpdatePreview();
        return true;
    }

    /// <summary>The map has moved: the plot that was looked at is not pointed at any more.</summary>
    internal void LookAway()
    {
        if (Draft.Way == Way.Look) Draft.Clear();
    }

    public void Do(Act act)
    {
        Follow();
        switch (act)
        {
            case Act.Look or Act.Commit or Act.PickVenue:
                Commit();
                break;
            case Act.LiftZones:
                Commit();
                if (HoldingZones) Draft.Take(Way.Spot);
                else Draft.Clear();
                break;
            case Act.DropZones:
                Take(Tool.CopyZones, Browsing, Choosing);
                break;
            case Act.AddStop:
                if (Draft.End is { } stop) ClickLineStop(stop);
                break;
            case Act.DropStop:
                _lineStops.RemoveAt(_lineStops.Count - 1);
                if (_lineStops.Count == 0) Extending = -1;
                PendingVersion++;
                break;
            case Act.FinishLine:
                FinishLine(false);
                break;
            case Act.PutDown:
                PutDown();
                break;
        }
        Follow();
    }

    /// <summary>What is laid out stands where the pointer would be.</summary>
    private void Follow()
    {
        // a question is about what was laid out; its answer needs no draft any more
        if (_main.Asking) Draft.Clear();
        Hover = Draft.Way == Way.Stops ? _lineStops.Count > 0 ? _lineStops[^1] : null : Draft.End;
        _dragStart = Draft.Start;
    }

    /// <summary>There is something to say yes to.</summary>
    public bool Confirmable => !_main.Asking && Draft.Confirm(_lineStops.Count) != Act.None;
    /// <summary>It can be built as it lies there.</summary>
    public bool Fitting => PreviewWhy == Obstacle.None && PreviewAffordable;
    /// <summary>There is something to take back, or to leave.</summary>
    public bool Cancellable => !_main.Asking && (Tool != Tool.Inspect || Choosing || _main.Domains.Current != Domain.None);

    public void ConfirmDraft()
    {
        if (!Confirmable) return;
        var act = Draft.Confirm(_lineStops.Count);
        // the city may have changed since the last frame
        _lastPreviewEnd = null;
        Follow();
        UpdatePreview();
        var fits = Fitting;
        Do(act);
        if (act == Act.Commit && fits) Draft.Clear();
    }

    public void CancelDraft() => Do(Draft.Cancel(_lineStops.Count, HoldingZones));

    public bool CanTurn => Tool == Tool.Ramp || Shape(Tool) is not null || HoldingZones;

    public void Turn()
    {
        if (HoldingZones) TurnCopied();
        else if (Tool == Tool.Ramp) TurnRamp();
        else if (Shape(Tool) is not null) TurnInterchange();
    }
}
