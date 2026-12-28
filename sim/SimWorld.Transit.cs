namespace OpenCity.Sim;

/// <summary>What public transport asks of the rest of the city, and what it keeps of a save.</summary>
public sealed partial class SimWorld
{
    /// <summary>Passengers handed from a bus to the metro or back since midnight.</summary>
    public int TransfersToday => Transit.Buses.TransfersToday;

    /// <summary>Whether people can change between buses that stop here and the metro.</summary>
    public bool IsInterchange(Int2 stop) => Transit.IsInterchange(stop);

    private void OnTransit(TransitEvent e)
    {
        switch (e)
        {
            case BusGo go: Dispatch(go.Trip); break;
            case BusRecall recall: Traffic.Recall(new HashSet<TripOwner> { recall.Bus }); break;
            case RideArrived r: OnRideArrived(r.Token, r.Seconds); break;
            case Stranded s: DriveOn(s.Token, s.From, s.To, s.Start); break;
            case StationLiftChanged: RevalueLand(); break;
        }
    }

    /// <summary>For tests: news from the buses and the metro, as if it had come from there.</summary>
    internal void TellOfTransit(TransitEvent e) => OnTransit(e);

    /// <summary>For tests: one passenger sent on a given way.</summary>
    internal void StartTransitTrip(int token, int from, int to, RidePlan plan, double now) => Transit.Board(token, from, to, plan, now);
    /// <inheritdoc cref="StartTransitTrip"/>
    internal void StartMetroTrip(int token, int from, int to, int s1, int s2, double now) => Transit.Board(token, from, to, RidePlan.ByMetro(s1, s2), now);

    private void RestoreMetro(SaveGame.Data d)
    {
        // saves made before metro lines had trains hold station pairs: each becomes a two-station line
        var lines = d.Metro is { } saved ? saved.Select(l => new SavedLine(l.Stations, l.Loop, l.Trains, l.Color))
            : d.MetroLines.Where(l => l.Length == 2).Select(l => new SavedLine(l, false, MetroNetwork.DefaultTrains, -1));
        Transit.Metro.Restore(lines, pairs: d.Metro is null, Clock.PhysicsSeconds);
    }

    private void RestoreBuses(SaveGame.Data d)
    {
        // how many buses set off depends on the time of day
        Transit.Buses.SetTime(Clock.MinuteOfDay, Clock.PhysicsSeconds);
        Transit.Buses.Restore(d.BusStops ?? [], (d.BusLines ?? []).Select(l => new SavedLine(l.Stops, l.Loop, l.Buses, l.Color, l.RushBuses ?? 0)), Clock.PhysicsSeconds);
        foreach (var b in d.Buildings)
            if (b.Kind == (byte)BuildingKind.CoachTerminal) Transit.Buses.AddTerminal(b.Id, b.Coaches ?? BusNetwork.DefaultBuses, Clock.PhysicsSeconds, joins: false, b.RushCoaches ?? 0);
    }
}
