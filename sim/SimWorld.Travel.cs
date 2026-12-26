namespace OpenCity.Sim;

/// <summary>What a trip would take each way, and the way to choose. The ends are road cells: From and To for a car, Start and End for anybody else.</summary>
internal readonly record struct Outlook(int From, int To, int Start, int End, RideQuote Rides, float Walk, TripChoice Trip)
{
    public bool NoWayOut => Start == -1 || End == -1;
    public bool Road => From >= 0 && To >= 0;
    /// <summary>Whether a car gets from one end to the other: both may be on roads that do not meet.</summary>
    public bool Drivable { get; init; }
}

/// <summary>Finds out what a trip would take, has <see cref="TripChooser"/> pick a way, and sends people off that way.</summary>
public sealed partial class SimWorld
{
    private int CellOf(int place) => place >= 0 ? Buildings[place]?.AccessCell ?? -1 : -1;

    private readonly WalkingDistance _onFootTo;
    private readonly FootCommute _footCommute;

    /// <summary>The door of a building on this street cell; without a building there, either side of the street.</summary>
    private Footing Door(int place, int cell) => cell >= 0 && StreetLife.DoorOf(this, place) is { } door && door.Cell == cell ? door : cell;

    /// <summary>Road cells a trip between two places starts and ends at; whichever of them lies outside is a gate.</summary>
    private (int from, int to) TripBetween(int from, int to, int who, Pathfinder by) =>
        from == Residents.Outside ? (Traffic.GateFor(CellOf(to), who, inbound: true, by), CellOf(to))
        : to == Residents.Outside ? (CellOf(from), Traffic.GateFor(CellOf(from), who, inbound: false, by))
        : (CellOf(from), CellOf(to));

    /// <summary>What a trip would take each way, and the way somebody would choose.</summary>
    /// <param name="by">The ways to drive: <see cref="Traffic.Paths"/> for those who set out, others for those who only look on.</param>
    internal Outlook Weigh(SetsOut who, Pathfinder by)
    {
        var (r, _, place, destination, _, commute, carFree, remembered) = who;
        var (from, to) = TripBetween(place, destination, r, by);
        // by transit, an end outside is not a gate but any portal
        int start = place == Residents.Outside ? OffMap : from, end = destination == Residents.Outside ? OffMap : to;
        var o = new Outlook(from, to, start, end, default, float.PositiveInfinity, default);
        if (o.NoWayOut) return o;
        var drive = o.Road ? by.TravelSeconds(from, to) + (place == Residents.Outside ? GateWait(from) : 0) : float.PositiveInfinity;
        o = o with { Drivable = float.IsFinite(drive) };
        // the road looks empty before the rush: commuters go by what it was like last time, or all of them would
        // pick the car every morning and jam it again
        if (commute) drive = Math.Max(drive, remembered);
        var walk = commute && place >= 0 && destination >= 0 ? _onFootTo.AllTheWay(Door(place, start), Door(destination, end)) : float.PositiveInfinity;
        var rides = RideBetween(Door(place, start), Door(destination, end));
        return o with { Rides = rides, Walk = walk, Trip = TripChooser.Choose(rides, from, to, carFree, drive, commute ? TripChooser.ParkingSeconds : TripChooser.ShopParkingSeconds, walk) };
    }

    private void StartTrip(SetsOut who)
    {
        var (r, token, place, destination, kind, commute, _, _) = who;
        var o = Weigh(who, Traffic.Paths);
        if (o.NoWayOut)
        {
            Life.NoWayOut(r);
            Life.TripEnded(token, true, 0);
            return;
        }
        var trip = o.Trip;
        if (trip.Mode == ShopMode.Car)
        {
            Life.GoesByCar(r, o.Road);
            if (!o.Road) Life.TripEnded(token, true, 0);
            else _carpool.Join(o.From, o.To, new(token, Lost: 0), kind, comesIn: place == Residents.Outside);
            return;
        }
        Life.GoesWithoutCar(r, trip.Mode);
        var (door, goal) = (Door(place, o.Start), Door(destination, o.End));
        if (trip.Mode == ShopMode.Walk) _footCommute.SetOut(token, o.Start, o.End, _onFootTo.SetOut(door, goal, Clock.PhysicsSeconds), Clock.PhysicsSeconds);
        else Transit.Board(token, door, goal, trip.Ride, Clock.PhysicsSeconds);
        Life.SetOff(r, commute);
    }

    /// <inheritdoc cref="TripChooser.Choose"/>
    /// <param name="start">Where a ride would start; <paramref name="from"/> is where a car would, -1 for nowhere. Likewise the ends.</param>
    internal TripChoice ChooseTrip(int start, int end, int from, int to, bool carFree, float drive, float parking) => TripChooser.Choose(RideBetween(start, end), from, to, carFree, drive, parking);

    /// <summary>Finds everybody who is on foot right now, all the way or to, from or between rides.</summary>
    internal void OnFoot(List<OnFoot> into)
    {
        Transit.Walkers(into);
        _footCommute.Walkers(into);
    }

    private RideQuote RideBetween(Footing from, Footing to)
    {
        var o = Transit.Quote(from, to);
        return new(o.Metro, o.ByMetro, o.Bus, o.ByBus, o.Both, o.ByBoth);
    }
}
