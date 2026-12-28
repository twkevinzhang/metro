using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Stations and bus stops that go on a line as they are built, and the buttons that finish a line drawn by hand.</summary>
public partial class ToolController
{
    /// <summary>Whether a click with this tool puts a stop on the line picked in the tray.</summary>
    public static bool Links(Tool t) => Settings.AutoLink && t is (Tool.Station or Tool.BusStop);

    /// <summary>The line that metro stations, and bus stops, go on; -1 is a new one.</summary>
    private readonly int[] _linkTo = [-1, -1];
    /// <summary>The newest line seen: when a newer one turns up, that is the one built last.</summary>
    private readonly int[] _newest = [-1, -1];
    private SimWorld? _linesOf;
    /// <summary>The stop that the new line begins at.</summary>
    private Int2? _linkFrom;
    /// <summary>The stop put down last: clicking it once more is no wish for a loop, that takes the other end.</summary>
    private Int2? _putDown;
    /// <summary>A station just built on the lines near it: until the pointer leaves, nothing more is offered there.</summary>
    private Int2? _joined;

    private static int Kind01(Tool t) => t is Tool.BusStop or Tool.BusLine ? 1 : 0;

    /// <summary>The lines of the network the tool in hand builds on, with their colour, number of stops and whether they run in a circle.</summary>
    public IReadOnlyList<(int Id, int Color, int Stops, bool Loop)> LinkLines { get; private set; } = [];
    public bool LinesFull { get; private set; }
    /// <summary>The colour the next new line gets.</summary>
    public int NextColor { get; private set; }
    /// <summary>The first stop of a new line stands, and waits for the second.</summary>
    public bool LineBegun => _linkFrom is not null;
    /// <summary>The line pointed at in the tray, to stand out on the map; -1 for none.</summary>
    public int Lit = -1;
    public int LinkTo => _linkTo[Kind01(Tool)];

    /// <summary>What a click would do; null when nothing is under the pointer or it cannot be done.</summary>
    public LinkQuote? Link { get; private set; }
    /// <summary>Running costs that a click would add, shown when a new bus line begins to run.</summary>
    public long PreviewDaily { get; private set; }

    /// <summary>Whether the line being drawn by hand can be opened as it is, and as a loop.</summary>
    public (bool Open, bool Loop) Ready { get; private set; }
    public int Drawn => _lineStops.Count;

    public void PickLink(int line)
    {
        _linkTo[Kind01(Tool)] = line;
        _linkFrom = _putDown = _joined = null;
        SetLink(null);
    }

    /// <summary>Call under the sim lock every frame.</summary>
    public void SyncLines(SimWorld w)
    {
        if (_linesOf != w)
        {
            _linesOf = w;
            _newest[0] = _newest[1] = _linkTo[0] = _linkTo[1] = -1;
            _linkFrom = _putDown = _joined = null;
        }
        Follow(0, w.Metro.Lines.Select(l => l.Id));
        Follow(1, w.Buses.Lines.Select(l => l.Id));
        var bus = Kind01(Tool) == 1;
        LinkLines = bus ? [.. w.Buses.Lines.Select(l => (l.Id, l.Color, l.Stops.Count, l.Loop))] : [.. w.Metro.Lines.Select(l => (l.Id, l.Color, l.Stations.Count, l.Loop))];
        LinesFull = LinkLines.Count >= (bus ? BusNetwork.MaxLines : MetroNetwork.MaxLines);
        NextColor = bus ? w.Buses.FreeColorOrDefault() : w.Metro.FreeColorOrDefault();
        Ready = Tool is Tool.BusLine or Tool.MetroLine ? (Drawn >= 2 && Fits(w, false), Drawn >= 1 && Fits(w, true)) : default;

        void Follow(int kind, IEnumerable<int> ids)
        {
            int newest = -1;
            var there = false;
            foreach (var id in ids)
            {
                newest = Mathf.Max(newest, id);
                there |= id == _linkTo[kind];
            }
            if (newest > _newest[kind])
            {
                _newest[kind] = _linkTo[kind] = newest;
                if (kind == Kind01(Tool)) _linkFrom = null;
            }
            else if (_linkTo[kind] >= 0 && !there) _linkTo[kind] = newest;
        }
    }

    private bool Fits(SimWorld w, bool loop)
    {
        if (loop && Extending < 0 && Drawn < 3) return false;
        if (Tool == Tool.BusLine) return !LinesFull;
        if (Extending < 0) return !LinesFull && w.QuoteMetroLine([.. _lineStops], loop) > 0;
        return w.QuoteMetroExtension(Extending, loop ? Closed(w) : [.. _lineStops]) is not null;
    }

    /// <summary>The stops clicked to draw a line on, and from there to the end it was not begun from.</summary>
    private Int2[] Closed(SimWorld w)
    {
        if (w.Metro.Line(Extending) is not { } line) return [.. _lineStops];
        var (a, b) = (w.Buildings[line.Stations[0]]!.Cell, w.Buildings[line.Stations[^1]]!.Cell);
        var end = a == _lineStops[0] ? b : a;
        return _lineStops[^1] == end ? [.. _lineStops] : [.. _lineStops, end];
    }

    /// <summary>The button that opens the line drawn by hand, back and forth or as a loop.</summary>
    public void OpenDrawn(bool loop)
    {
        if (!(loop ? Ready.Loop : Ready.Open)) return;
        if (loop && Extending >= 0)
        {
            Int2[] way = [];
            _main.Host.ReadLocked(w => way = Closed(w));
            _lineStops.Clear();
            _lineStops.AddRange(way);
            PendingVersion++;
            FinishLine(false);
        }
        else FinishLine(loop);
    }

    public void DropDrawn() => ClearLine();

    private void SetLink(LinkQuote? quote)
    {
        if (quote is null && Link is null) return;
        if (quote is not null && Link is not null && quote.Loop == Link.Loop && quote.Stops.SequenceEqual(Link.Stops)
            && quote.Joins.Select(j => j.Line).SequenceEqual(Link.Joins.Select(j => j.Line)) && quote.Joins.Zip(Link.Joins).All(j => j.First.Plan.Stops.SequenceEqual(j.Second.Plan.Stops))) return;
        Link = quote;
        PendingVersion++;
    }

    private LinkQuote QuoteLink(SimWorld w, Int2 h)
    {
        var quote = Tool == Tool.Station ? w.QuoteLinkStation(h, LinkTo, _linkFrom) : w.QuoteLinkStop(h, LinkTo, _linkFrom);
        return h == _putDown && quote is { Loop: true, Builds: false } ? quote with { Why = Obstacle.OnThisLine } : quote;
    }

    /// <summary>Shows what a click would do; returns the colour of the line, which the thing in hand wears.</summary>
    private int Preview(SimWorld w, Int2 h, ref long cost, int color)
    {
        if (h != _joined) _joined = null;
        else
        {
            (PreviewWhy, cost) = (Obstacle.None, 0);
            SetLink(null);
            return color;
        }
        var quote = QuoteLink(w, h);
        PreviewWhy = quote.Why;
        cost = quote.Cost;
        PreviewDaily = Tool == Tool.BusStop ? quote.Daily : 0;
        SetLink(quote.Why == Obstacle.None ? quote : null);
        // on lines that pass near, and on no other, it wears the colour of the first of them
        return quote is { Joins: [var near, ..], Stops.Count: 1 } && w.Metro.Line(near.Line) is { } on ? on.Color : color;
    }

    private void CommitLink(Int2 h)
    {
        if (h == _joined) return;
        LinkQuote? quote = null;
        _main.Host.ReadLocked(w => quote = QuoteLink(w, h));
        var (tool, line, from) = (Tool, LinkTo, _linkFrom);
        if (quote is not { Why: Obstacle.None } q)
        {
            _main.Host.Enqueue(tool == Tool.Station ? new LinkStation(h, line, from) : new LinkStop(h, line, from));
            return;
        }
        var first = q.Stops.Count == 1;
        // a new line may begin at a stop that stands: nothing to build yet
        if (first && !q.Builds)
        {
            _linkFrom = h;
            SetLink(null);
            Committed?.Invoke(tool);
            return;
        }
        void Build(bool bond)
        {
            _main.Host.Enqueue(tool == Tool.Station ? new LinkStation(h, line, from, bond, q.Loop) : new LinkStop(h, line, from, q.Loop));
            if (Tool == tool) _putDown = h;
            if (Tool == tool && line >= 0 && q.Joins.Count > 0) _joined = h;
            if (first && line < 0 && Tool == tool) _linkFrom = h;
            SetLink(null);
            Committed?.Invoke(tool);
        }
        if (tool == Tool.BusStop || q.Cost == 0) Build(false);
        else _main.AskPay(new MetroQuote(first ? q.Joins.Count > 0 ? "pay.link" : "pay.station" : line < 0 ? "pay.line" : q.Builds ? "pay.link" : "pay.extend", q.Cost, q.Daily, q.BreakEven), Build);
    }
}
