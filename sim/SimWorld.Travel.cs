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

    /// <summary>How much of a bad drive is still remembered after each commute made some other way: half of it after a week.</summary>
    private const float DriveMemory = 0.95f;

    private void StartTrip(int r, int place, int destination, byte kind, double now)
    {
        var token = People.Token(r);
        var (from, to) = TripBetween(place, destination, r);
        // by transit, an end outside is not a gate but any portal
        int start = place == Residents.Outside ? OffMap : from, end = destination == Residents.Outside ? OffMap : to;
        if (start == -1 || end == -1)
        {
            People.Drives[r] = false; // nobody drove: nothing to remember
            FinishTrip(token, true, 0);
            return;
        }
        var comingIn = place == Residents.Outside;
        var road = from >= 0 && to >= 0;
        var drive = road ? Traffic.Paths.TravelSeconds(from, to) + (comingIn ? GateWait(from) : 0) : float.PositiveInfinity;
        // the road looks empty before the rush: commuters go by what it was like last time, or all of them would
        // pick the car every morning and jam it again
        var commute = People.State[r] is ResidentState.ToWork or ResidentState.ToHome;
        if (commute) drive = Math.Max(drive, People.LastDrive[r] * 60 / (float)SimClock.CalendarPerPhysics);
        var trip = ChooseTrip(start, end, from, to, Residents.CarFree(r), drive, commute ? MetroNetwork.ParkingSeconds : CommerceSpecs.ShopParkingSeconds);
        People.Ride[r] = trip.Mode;
        if (trip.Mode == ShopMode.Car)
        {
            People.Drives[r] = road;
            if (!road) FinishTrip(token, true, 0);
            else Share(from, to, token, kind, comingIn);
            return;
        }
        if (trip.Plan is { } plan) StartTransitTrip(token, start, end, plan, now);
        else if (trip.Mode == ShopMode.Bus) StartBusTrip(token, start, end, trip.A, trip.B, now);
        else StartMetroTrip(token, start, end, trip.A, trip.B, now);
        People.Drives[r] = false;
        if (commute) People.LastDrive[r] *= DriveMemory;
    }

    /// <summary>A way to make a trip. A and B: the stops or stations to ride between; Plan: a bus and the metro together.</summary>
    internal readonly record struct TripChoice(ShopMode Mode, float Seconds, int A = -1, int B = -1, TransitPlan? Plan = null);

    /// <summary>The best of each kind of ride between two places, +inf where there is none.</summary>
    private readonly record struct TransitOffer(float Metro, int M1, int M2, float Bus, int S1, int S2, float Both, TransitPlan Plan);

    private TransitOffer FindTransit(int start, int end)
    {
        var metro = MetroSeconds(start, end, out var m1, out var m2);
        var bus = BusSeconds(start, end, out var s1, out var s2);
        var both = TransitSeconds(start, end, out var plan);
        return new(metro, m1, m2, bus, s1, s2, both, plan);
    }

    /// <summary>Whichever is fastest door to door right now: car, metro, bus, or bus and metro together. An unreachable place is a car trip of endless length.</summary>
    /// <param name="start">Where a ride would start; <paramref name="from"/> is where a car would, -1 for nowhere. Likewise the ends.</param>
    internal TripChoice ChooseTrip(int start, int end, int from, int to, bool carFree, float drive, float parking) => Choose(FindTransit(start, end), from, to, carFree, drive, parking);

    private static TripChoice Choose(in TransitOffer o, int from, int to, bool carFree, float drive, float parking)
    {
        var car = drive + parking;
        // people without a car ride whenever transit is not absurdly slower; drivers only when it is faster
        var limit = carFree ? car * 2 + 120 : car;
        // on a long trip a train is worth a little extra time to a driver: no traffic, no parking
        var railLimit = carFree || from < 0 || to < 0 ? limit : car + MetroNetwork.DriverSlack(Grid.FromIndex(from).ManhattanTo(Grid.FromIndex(to)));
        if (o.Both < railLimit && o.Both < o.Bus && o.Both < o.Metro) return new(ShopMode.Metro, o.Both, Plan: o.Plan);
        if (o.Bus < limit && o.Bus <= o.Metro) return new(ShopMode.Bus, o.Bus, o.S1, o.S2);
        return o.Metro < railLimit ? new(ShopMode.Metro, o.Metro, o.M1, o.M2) : new(ShopMode.Car, car);
    }
}
