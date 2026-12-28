using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Taking hold of a metro line between two stops and pulling it over to a station.</summary>
public partial class ToolController
{
    /// <summary>The hop held with the button down, and where it was taken; it counts as pulled once the pointer has left that cell.</summary>
    private (int Line, int Hop, Int2 From)? _held;

    /// <summary>The hop that is being pulled: after which stop of which line.</summary>
    public (int Line, int Hop)? Pulling { get; private set; }

    /// <summary>Takes hold of the line under the pointer; at a stop of its own there is nothing to pull.</summary>
    private void Hold(Int2 at)
    {
        if (_main.MetroHopAt(at) is not { } hop) return;
        var stop = false;
        _main.Host.ReadLocked(w => stop = w.BuildingOn(at) is { } b && w.Metro.Line(hop.Line) is { } line && line.Stations.Contains(b.Id));
        if (!stop) _held = (hop.Line, hop.Hop, at);
    }

    private void LetGo()
    {
        if (_held is null) return;
        _held = null;
        if (Pulling is null) return;
        Pulling = null;
        _lastPreviewEnd = null;
        SetLink(null);
        PendingVersion++;
    }

    /// <summary>The station under the pointer or right next to it.</summary>
    private static Int2? StationBy(SimWorld w, Int2 h)
    {
        bool Stands(Int2 c) => Grid.InBounds(c) && w.BuildingOn(c) is { Kind: BuildingKind.MetroStation };
        if (Stands(h)) return h;
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
            if (Stands(h + new Int2(dx, dy))) return h + new Int2(dx, dy);
        return null;
    }

    /// <summary>Shows where the pulled line would run; true while one is held away from where it was taken.</summary>
    private bool PreviewPull()
    {
        // let go over a panel, where no click arrives
        if (_held is not null && !Input.IsMouseButtonPressed(MouseButton.Left)) LetGo();
        if (_held is not { } held || Hover is not { } h || Pulling is null && h == held.From) return false;
        if (Pulling is null) PendingVersion++;
        Pulling = (held.Line, held.Hop);
        (PreviewWhy, PreviewCost, PreviewDaily, PreviewGone, PreviewInWay) = (Obstacle.None, 0, 0, [], null);
        _model.Visible = _arrow.Visible = false;
        HideReach();
        Int2? over = null;
        var color = Colors.White;
        _main.Host.ReadLocked(w =>
        {
            if (w.Metro.Line(held.Line) is not { } line || held.Hop >= line.Stations.Count) return;
            color = Palette.MetroLine(line.Color);
            over = StationBy(w, h);
            if (over is { } s)
            {
                var quote = w.QuotePullMetroLine(held.Line, held.Hop, s);
                (PreviewWhy, PreviewCost) = (quote.Why, quote.Cost);
                PreviewAffordable = quote.Cost <= w.Budget.Money || w.Budget.CanIssueBond(quote.Cost);
                // where it cannot go it lies as it did
                SetLink(quote.Why == Obstacle.None ? quote : null);
                return;
            }
            // no station yet: the line follows the pointer
            var stops = line.Stations.ConvertAll(id => Grid.Index(w.Buildings[id]!.Cell));
            var passes = stops.Contains(Grid.Index(h));
            stops.Insert(held.Hop + 1, Grid.Index(h));
            SetLink(passes ? null : new LinkQuote(Obstacle.None, false, stops, line.Loop, 0, 0, 0));
        });
        _ghost.InstanceCount = over is null ? 0 : 1;
        if (over is not { } at) return true;
        _ghost.SetInstanceTransform(0, new Transform3D(Basis.Identity.Scaled(new Vector3(1, 4, 1)), new Vector3((at.X + 0.5f) * Grid.CellMeters, 0, (at.Y + 0.5f) * Grid.CellMeters)));
        _ghost.SetInstanceColor(0, PreviewWhy == Obstacle.None && PreviewAffordable ? new Color(color, 0.75f) : new Color(1f, 0.2f, 0.2f, 0.55f));
        return true;
    }

    /// <summary>The button is up: over a station the line goes there once it is paid for, anywhere else it springs back. False when no line was pulled.</summary>
    private bool CommitPull()
    {
        if (_held is not { } held) return false;
        var pulled = Pulling is not null;
        LetGo();
        if (!pulled) return false;
        if (Hover is not { } h) return true;
        LinkQuote? quote = null;
        Int2? station = null;
        _main.Host.ReadLocked(w =>
        {
            station = StationBy(w, h);
            if (station is { } s) quote = w.QuotePullMetroLine(held.Line, held.Hop, s);
        });
        if (station is not { } to || quote is not { Why: Obstacle.None } q) return true;
        void Build(bool bond) => _main.Host.Enqueue(new PullMetroLine(held.Line, held.Hop, to, bond));
        if (q.Cost == 0) Build(false);
        else _main.AskPay(new MetroQuote("pay.pull", q.Cost, q.Daily, q.BreakEven), Build);
        return true;
    }
}
