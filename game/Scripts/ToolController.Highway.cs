using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>The second highway in hand: pulled in from the edge of the map in one straight line.</summary>
public partial class ToolController
{
    /// <summary>How near the edge a drag may begin to begin at it.</summary>
    private const int NearEdge = 3;

    /// <summary>Whether the highway in hand would end where no street goes on.</summary>
    public bool PreviewLoose { get; private set; }

    /// <summary>The line the question on screen is about, which stays drawn until it is answered.</summary>
    private (Int2 Edge, Int2 End)? _asked;

    private static Int2 ToEdge(Int2 c)
    {
        const int last = Grid.Size - 1;
        var near = Math.Min(Math.Min(c.X, last - c.X), Math.Min(c.Y, last - c.Y));
        return near == c.X ? new(0, c.Y) : near == last - c.X ? new(last, c.Y) : near == c.Y ? new(c.X, 0) : new(c.X, last);
    }

    /// <summary>The line a drag means: from the edge next to where it began, straight in as far as it goes. It may be drawn the other way round too.</summary>
    private static (Int2 Edge, Int2 End) Straight(Int2 a, Int2 h)
    {
        Int2 one = ToEdge(a), other = ToEdge(h);
        var (from, edge, to) = a.ManhattanTo(one) <= h.ManhattanTo(other) ? (a, one, h) : (h, other, a);
        if (from.ManhattanTo(edge) > NearEdge || SimWorld.WayIn(edge) is not { } way) return (from, from);
        return (edge, way is Dir4.E or Dir4.W ? new(to.X, edge.Y) : new(edge.X, to.Y));
    }

    private void PreviewHighway(Int2 a, Int2 h, List<Int2> cells, List<Color> tints, out long cost)
    {
        var (edge, end) = _asked ?? Straight(a, h);
        var price = 0L;
        Rect(edge, end, cells);
        _main.Host.ReadLocked(w =>
        {
            PreviewWhy = w.WhyNoHighway(edge, end);
            if (PreviewWhy != Obstacle.None) return;
            price = w.QuoteHighway(edge, end);
            PreviewLoose = !w.HighwayLeadsOn(edge, end);
            var lights = w.CrossedByHighway(edge, end);
            // the streets it crosses stand out, and its end while no street goes on there
            tints.AddRange(cells.Select(c => lights.Contains(c) ? new Color(0.55f, 0.8f, 1f, 0.85f) : c == end && PreviewLoose ? new Color(1f, 0.75f, 0.2f, 0.85f) : new Color(0.4f, 1f, 0.5f, 0.55f)));
        });
        if (PreviewWhy == Obstacle.None) PreviewDaily = SimWorld.OwnHighwayUpkeep;
        cost = price;
    }

    private void CommitHighway(Int2 a, Int2 h)
    {
        var (edge, end) = Straight(a, h);
        _lastPreviewEnd = null;
        var price = 0L;
        var ready = false;
        _main.Host.ReadLocked(w =>
        {
            price = w.QuoteHighway(edge, end);
            ready = w.MayChooseLast && w.WhyNoHighway(edge, end) == Obstacle.None && w.Budget.Money >= price;
        });
        void Build() => _main.Host.Enqueue(new PlaceHighway(edge, end));
        // refused: the city says why, and nothing is spent
        if (!ready) Build();
        else
        {
            _main.Ask("ask.OwnHighway", $"${price:#,0}\n{L10n.T("ask.OwnHighway.never")}", () =>
            {
                Build();
                Committed?.Invoke(Tool.OwnHighway);
                SetTool(Tool.Inspect);
            }, "ask.OwnHighway.yes", "ask.signature.no");
            _asked = (edge, end);
        }
    }

    /// <summary>Asks whether the city takes the metro. There is nothing to place: the tools for it open.</summary>
    internal void AskMetro()
    {
        if (Tool != Tool.Inspect) Browse(Domain.None);
        _main.Ask("ask.TakeMetro", $"${SimWorld.LastStageCost:#,0}\n{L10n.T("ask.TakeMetro.never")}", () =>
        {
            _main.Host.Enqueue(new ChooseMetro());
            Committed?.Invoke(Tool.TakeMetro);
            SetTool(Tool.Inspect);
        }, "ask.TakeMetro.yes", "ask.signature.no");
    }
}
