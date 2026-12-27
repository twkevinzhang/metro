namespace OpenCity.Sim;

/// <summary>One part of a ride: a walk, or so many stops of a line from one position of its route to another.</summary>
public readonly record struct RideLeg(ShopMode Mode, WalkEnd From, WalkEnd To, int Line = -1, int Board = -1, int Alight = -1);

/// <summary>Where a passenger is who is not on foot: at a stop, by its cell, or a station, by its building; or aboard a vehicle, by its number, else -1.</summary>
public readonly record struct RiderAt(int Token, ShopMode Mode, int Stop, int Vehicle);

public sealed partial class TransitSystem
{
    /// <summary>Takes a ride apart, from door to door. An end that is <see cref="RidePlan.OffMap"/> has no walk.</summary>
    /// <param name="atRush">As the plan was asked for, see <see cref="Quote"/>.</param>
    public void Legs(int from, int to, in RidePlan plan, List<RideLeg> into, bool atRush = false)
    {
        into.Clear();
        WalkEnd? at = from == RidePlan.OffMap ? null : new(WalkEndKind.Door, from);
        if (plan.BusIn1 >= 0) ByBus(plan.BusIn1, plan.BusIn2);
        if (plan.Station1 >= 0) ByMetro(plan.Station1, plan.Station2);
        if (plan.BusOut1 >= 0) ByBus(plan.BusOut1, plan.BusOut2);
        if (to != RidePlan.OffMap) WalkTo(new(WalkEndKind.Door, to));

        void WalkTo(WalkEnd next)
        {
            if (at is { } here) into.Add(new(ShopMode.Walk, here, next));
            at = next;
        }

        void Ride(ShopMode mode, WalkEnd next, (int line, int board, int alight) leg)
        {
            into.Add(new(mode, at!.Value, next, leg.line, leg.board, leg.alight));
            at = next;
        }

        void ByBus(int stop, int dest)
        {
            WalkTo(new(WalkEndKind.Stop, stop));
            for (var guard = 0; !Buses.Network.SamePlace(stop, dest) && guard < BusNetwork.MaxLines; guard++)
            {
                if (!float.IsFinite(Buses.Network.Plan(stop, dest, out var leg, atRush)) || Buses.Network.Line(leg.line) is not { } line) return;
                Ride(ShopMode.Bus, new(WalkEndKind.Stop, stop = line.Route[leg.alight]), leg);
            }
            // out of a terminal they go by the side that is nearest
            at = new(WalkEndKind.Stop, dest);
        }

        void ByMetro(int station, int dest)
        {
            WalkTo(new(WalkEndKind.Station, station));
            for (var guard = 0; station != dest && guard < MetroNetwork.MaxLines; guard++)
            {
                if (!float.IsFinite(Metro.Network.Plan(station, dest, out var leg)) || Metro.Network.Line(leg.line) is not { } line) return;
                Ride(ShopMode.Metro, new(WalkEndKind.Station, station = line.Route[leg.alight]), leg);
            }
        }
    }

    /// <summary>Finds everybody who waits or rides right now.</summary>
    public void Riders(List<RiderAt> into)
    {
        into.Clear();
        Buses.RidersAt(into);
        Metro.RidersAt(into);
    }
}

public sealed partial class BusService
{
    private Pathfinder? _aside;

    /// <summary>
    /// For those who only look on: whatever <paramref name="look"/> asks about buses is worked out apart. Passengers go by
    /// ways that are found when they are first asked for, so that asking early would send them another way.
    /// </summary>
    public void Aside(Action look)
    {
        _aside ??= new Pathfinder(_roads, Speed);
        _aside.Epoch++;
        Network.Aside(_aside, look);
    }

    /// <summary>The roads a bus drives from one stop to the next, both ends included. Only within <see cref="Aside"/>.</summary>
    public void LegPath(int from, int to, List<int> cells) => _aside!.Way(from, to, cells);

    internal void RidersAt(List<RiderAt> into)
    {
        foreach (var stop in Network.Stops.Values)
            foreach (var r in stop.Queue) into.Add(new(r.Token, ShopMode.Bus, stop.Cell, -1));
        foreach (var bus in _buses.Values)
            foreach (var r in bus.Riders) into.Add(new(r.Token, ShopMode.Bus, -1, bus.Id));
    }
}

public sealed partial class MetroService
{
    internal void RidersAt(List<RiderAt> into)
    {
        foreach (var (station, platform) in Network.Platforms)
            foreach (var r in platform) into.Add(new(r.Token, ShopMode.Metro, station, -1));
        foreach (var t in _trains.Values)
            foreach (var r in t.Riders) into.Add(new(r.Token, ShopMode.Metro, -1, t.Id));
    }
}
