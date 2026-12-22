namespace OpenCity.Sim;

/// <summary>Finds out what a trip would take, has <see cref="TripChooser"/> pick a way, and sends people off that way.</summary>
public sealed partial class SimWorld
{
    private int CellOf(int place) => place >= 0 ? Buildings[place]?.AccessCell ?? -1 : -1;

    /// <summary>Road cells a trip between two places starts and ends at; whichever of them lies outside is a gate.</summary>
    private (int from, int to) TripBetween(int from, int to, int who) =>
        from == Residents.Outside ? (GateFor(CellOf(to), who, inbound: true), CellOf(to))
        : to == Residents.Outside ? (CellOf(from), GateFor(CellOf(from), who, inbound: false))
        : (CellOf(from), CellOf(to));

    private void StartTrip(SetsOut who)
    {
        var (r, token, place, destination, kind, commute, carFree, remembered) = who;
        var (from, to) = TripBetween(place, destination, r);
        // by transit, an end outside is not a gate but any portal
        int start = place == Residents.Outside ? OffMap : from, end = destination == Residents.Outside ? OffMap : to;
        if (start == -1 || end == -1)
        {
            Life.NoWayOut(r);
            Life.TripEnded(token, true, 0);
            return;
        }
        var comingIn = place == Residents.Outside;
        var road = from >= 0 && to >= 0;
        var drive = road ? Traffic.Paths.TravelSeconds(from, to) + (comingIn ? GateWait(from) : 0) : float.PositiveInfinity;
        // the road looks empty before the rush: commuters go by what it was like last time, or all of them would
        // pick the car every morning and jam it again
        if (commute) drive = Math.Max(drive, remembered);
        var trip = ChooseTrip(start, end, from, to, carFree, drive, commute ? TripChooser.ParkingSeconds : TripChooser.ShopParkingSeconds);
        if (trip.Mode == ShopMode.Car)
        {
            Life.GoesByCar(r, road);
            if (!road) Life.TripEnded(token, true, 0);
            else _carpool.Join(from, to, new(token, Lost: 0), kind, comingIn);
            return;
        }
        Life.GoesByTransit(r, trip.Mode);
        Transit.Board(token, start, end, trip.Ride, Clock.PhysicsSeconds);
        Life.Boarded(r, commute);
    }

    /// <inheritdoc cref="TripChooser.Choose"/>
    /// <param name="start">Where a ride would start; <paramref name="from"/> is where a car would, -1 for nowhere. Likewise the ends.</param>
    internal TripChoice ChooseTrip(int start, int end, int from, int to, bool carFree, float drive, float parking) => TripChooser.Choose(RideBetween(start, end), from, to, carFree, drive, parking);

    private RideQuote RideBetween(int from, int to)
    {
        var o = Transit.Quote(from, to);
        return new(o.Metro, o.ByMetro, o.Bus, o.ByBus, o.Both, o.ByBoth);
    }
}
