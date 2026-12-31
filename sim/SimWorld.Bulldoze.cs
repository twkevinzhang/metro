namespace OpenCity.Sim;

/// <summary>The one field of the city's life the bulldozer is kept to.</summary>
public sealed record Scope(bool Roads = false, bool Buses = false, ZoneType Zone = ZoneType.None, params BuildingKind[] Kinds);

/// <summary>What the bulldozer would take from a rectangle.</summary>
public sealed class Doomed
{
    public readonly HashSet<int> Buildings = [];
    public readonly HashSet<Interchange> Interchanges = [];
    public readonly HashSet<Roundabout> Roundabouts = [];
    public readonly HashSet<Ramp> Ramps = [];
    /// <summary>Cells that lose their elevated road, their street, their zoning, their bus stop, their bus lane, their crosswalk, their footbridge.</summary>
    public readonly List<int> Decks = [], Streets = [], Zones = [], Stops = [], BusLanes = [], Crosswalks = [], Bridges = [];
    /// <summary>Every cell something goes from: whole lots, ramps and interchanges.</summary>
    public readonly HashSet<Int2> Cells = [];
    public long Cost;
}

/// <summary>Tearing down, everything or only what belongs to one field.</summary>
public sealed partial class SimWorld
{
    /// <summary>What would go from a rectangle, and for how much; <paramref name="only"/> null for whatever is there. Stops and bus lanes go for nothing, as with their own tools.</summary>
    /// <param name="byHand">The player points at it: on a single cell with a crosswalk only that goes, and the street the next time.</param>
    public Doomed Doomed(Int2 a, Int2 b, Scope? only, bool byHand = false)
    {
        var d = new Doomed();
        if (byHand && a == b && only is null or { Roads: true } && Grid.InBounds(a) && Crossings.Bridge(Grid.Index(a)))
        {
            d.Bridges.Add(Grid.Index(a));
            d.Cells.Add(a);
            return d;
        }
        if (byHand && a == b && only is null or { Roads: true } && Grid.InBounds(a) && Crossings.Midway(Grid.Index(a)))
        {
            d.Crosswalks.Add(Grid.Index(a));
            d.Cells.Add(a);
            return d;
        }
        var area = Rect(a, b).ToHashSet();
        foreach (var c in area)
        {
            var i = Grid.Index(c);
            if (only is null or { Roads: true })
            {
                if (InterchangeAt(c) is { Aloft: not Aloft.None } up)
                {
                    d.Interchanges.Add(up);
                    continue;
                }
                // what is on top goes first, and hides what is below it
                if (Roads.IsBeside(i))
                {
                    foreach (var r in Roads.RampsBeside(c)) d.Ramps.Add(r);
                    continue;
                }
                if (Roads.IsCovered(i))
                {
                    if (Roads.RampAt(c) is { } ramp) d.Ramps.Add(ramp);
                    else d.Decks.Add(i);
                    continue;
                }
                if (InterchangeAt(c) is { } it) d.Interchanges.Add(it);
                if (Roads.RoundaboutAt(c) is { } round)
                {
                    d.Roundabouts.Add(round);
                    // the streets cross again without it: they go too when it is not all that was meant
                    var all = area.Count > round.Cells.Count() && round.Cells.All(area.Contains);
                    if (all && (c == round.Centre || Roads.IsRingJoint(i) && Roads.IsIntersection(i))) d.Streets.Add(i);
                    continue;
                }
                if (Roads.Lanes[i] > 0 && !Roads.Highway[i] && !IsFixedGate(i)) d.Streets.Add(i);
            }
            if (only is { Buses: true })
            {
                if (Buses.Stops.ContainsKey(i) && WhyBusStopStays(c) == Obstacle.None) d.Stops.Add(i);
                if (Roads.BusLane[i]) d.BusLanes.Add(i);
            }
            if (Zones[i] != ZoneType.None && (only is null || Zones[i] == only.Zone)) d.Zones.Add(i);
            if (BuildingOn(c) is { } on && !Specs.IsSignature(on.Kind) && (only is null || (on.Kind == BuildingKind.Zoned ? on.Zone == only.Zone : only.Kinds.Contains(on.Kind)))) d.Buildings.Add(on.Id);
        }
        d.Cost = Specs.BulldozeCost * (long)(d.Buildings.Count + d.Interchanges.Count + d.Roundabouts.Count + d.Ramps.Count + d.Decks.Count + d.Streets.Count);
        foreach (var cells in new[] { d.Decks, d.Streets, d.Zones, d.Stops, d.BusLanes }) d.Cells.UnionWith(cells.Select(Grid.FromIndex));
        foreach (var id in d.Buildings) d.Cells.UnionWith(Lot(Buildings[id]!.Cell, Buildings[id]!.Size));
        foreach (var r in d.Ramps) d.Cells.UnionWith(r.Cells);
        foreach (var it in d.Interchanges) d.Cells.UnionWith(Box(it).Where(Grid.InBounds));
        foreach (var r in d.Roundabouts) d.Cells.UnionWith(r.Cells);
        return d;
    }

    public bool Bulldoze(Int2 a, Int2 b, Scope? only = null, bool byHand = false)
    {
        var d = Doomed(a, b, only, byHand);
        if (d.Cells.Count == 0 && (only is not null || Rect(a, b).Any(c => BuildingOn(c) is { } on && Specs.IsSignature(on.Kind))))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(d.Cost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        var roadsChanged = d.Interchanges.Count + d.Roundabouts.Count + d.Ramps.Count + d.Decks.Count > 0;
        foreach (var it in d.Interchanges) TakeAway(it);
        foreach (var r in d.Roundabouts) Roads.RemoveRoundabout(Grid.Index(r.Centre));
        foreach (var id in d.Buildings) Demolish(id);
        foreach (var i in d.Zones) _land.Clear(i);
        foreach (var i in d.Decks) Roads.Set(RoadNetwork.Deck(i), 0);
        foreach (var i in d.Streets)
        {
            if (Roads.Lanes[i] == 0) continue;
            Roads.Set(i, 0);
            roadsChanged = true;
        }
        foreach (var r in d.Ramps) Roads.RemoveRamp(r);
        DropLoose();
        foreach (var i in d.Stops) Transit.Buses.RemoveStop(i, Clock.PhysicsSeconds);
        FreeBusLanes(d.BusLanes);
        foreach (var i in d.Crosswalks) TakeCrosswalk(i);
        foreach (var i in d.Bridges) TakeFootbridge(i);
        CityVersion++;
        if (roadsChanged) AfterRoadsChanged();
        return true;
    }

    private void FreeBusLanes(List<int> cells)
    {
        if (cells.Count == 0) return;
        foreach (var i in cells) Roads.BusLane[i] = false;
        Roads.Touch();
        Transit.Buses.BusLanesChanged();
    }
}
