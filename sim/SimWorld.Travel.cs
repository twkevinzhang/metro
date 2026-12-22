namespace OpenCity.Sim;

/// <summary>How somebody gets from one place to another: by car or by whichever ride is quicker.</summary>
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
        var trip = ChooseTrip(start, end, from, to, carFree, drive, commute ? MetroNetwork.ParkingSeconds : CommerceSpecs.ShopParkingSeconds);
        if (trip.Mode == ShopMode.Car)
        {
            Life.GoesByCar(r, road);
            if (!road) Life.TripEnded(token, true, 0);
            else Share(from, to, token, kind, comingIn);
            return;
        }
        Life.GoesByTransit(r, trip.Mode);
        Transit.Board(token, start, end, trip.Ride, Clock.PhysicsSeconds);
        Life.Boarded(r, commute);
    }

    /// <summary>A way to make a trip. Ride means nothing when it is by car.</summary>
    internal readonly record struct TripChoice(ShopMode Mode, float Seconds, RidePlan Ride = default);

    /// <summary>Whichever is fastest door to door right now: car, metro, bus, or bus and metro together. An unreachable place is a car trip of endless length.</summary>
    /// <param name="start">Where a ride would start; <paramref name="from"/> is where a car would, -1 for nowhere. Likewise the ends.</param>
    internal TripChoice ChooseTrip(int start, int end, int from, int to, bool carFree, float drive, float parking) => Choose(Transit.Quote(start, end), from, to, carFree, drive, parking);

    private static TripChoice Choose(in TransitQuote o, int from, int to, bool carFree, float drive, float parking)
    {
        var car = drive + parking;
        // people without a car ride whenever transit is not absurdly slower; drivers only when it is faster
        var limit = carFree ? car * 2 + 120 : car;
        // on a long trip a train is worth a little extra time to a driver: no traffic, no parking
        var railLimit = carFree || from < 0 || to < 0 ? limit : car + MetroNetwork.DriverSlack(Grid.FromIndex(from).ManhattanTo(Grid.FromIndex(to)));
        if (o.Both < railLimit && o.Both < o.Bus && o.Both < o.Metro) return new(ShopMode.Metro, o.Both, o.ByBoth);
        if (o.Bus < limit && o.Bus <= o.Metro) return new(ShopMode.Bus, o.Bus, o.ByBus);
        return o.Metro < railLimit ? new(ShopMode.Metro, o.Metro, o.ByMetro) : new(ShopMode.Car, car);
    }
}
