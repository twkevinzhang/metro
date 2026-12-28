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
        Tool.Bulldoze or Tool.BusLane or Tool.ZoneR or Tool.ZoneC => Way.Span,
        Tool.MetroLine or Tool.BusLine => Way.Stops,
        Tool.CopyZones => Way.Lift,
        Tool.Event => Way.Venue,
        _ => IsRoad(t) || Kind(t) != IndustryKind.None ? Way.Span : Way.Spot,
    };

    internal Int2? CellAt(Vector2 screen) => CellUnder(screen);

    internal void Tap(Vector2 at) => Do(Draft.Tap(CellUnder(at)));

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
