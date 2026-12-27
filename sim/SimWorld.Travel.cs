namespace OpenCity.Sim;

/// <summary>What a trip would take each way, and the way to choose. The ends are road cells: From and To for a car, Start and End for anybody else.</summary>
internal readonly record struct Outlook(int From, int To, int Start, int End, RideQuote Rides, float Walk, TripChoice Trip)
{
    public bool NoWayOut => Start == -1 || End == -1;
    public bool Road => From >= 0 && To >= 0;
    /// <summary>Whether a car gets from one end to the other: both may be on roads that do not meet.</summary>
    public bool Drivable { get; init; }
    /// <summary>The space they are to have at the other end, where one is needed and there is one.</summary>
    public Space? Space { get; init; }
    /// <summary>Where the car stands that they came in, when they leave a place they drove to.</summary>
    public Space? Parked { get; init; }
    /// <summary>They could drive there if only there were a space.</summary>
    public bool NoSpace { get; init; }
}

/// <summary>Finds out what a trip would take, has <see cref="TripChooser"/> pick a way, and sends people off that way.</summary>
public sealed partial class SimWorld
{
    /// <summary>What money means to people on their way.</summary>
    internal TripPrices Prices => TripPrices.Of(Tuning.MinutesPerDollar, Tuning.FuelPerMinute);

    /// <summary>Dollars one way for a space that is not at the door: the fee is for there and back.</summary>
    private static float FeeFor(in Space space, int destination) => space.Place == destination ? 0 : Specs.ParkingFee / 2f;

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
    /// <param name="live">They set out now, and go by the spaces there are; others by those they may count on.</param>
    /// <param name="drove">For those who only look on: they are known to have driven there last time.</param>
    internal Outlook Weigh(SetsOut who, Pathfinder by, bool live, bool drove = false)
    {
        var (r, token, place, destination, kind, commute, carFree, remembered) = who;
        var (from, to) = TripBetween(place, destination, r, by);
        // by transit, an end outside is not a gate but any portal
        int start = place == Residents.Outside ? OffMap : from, end = destination == Residents.Outside ? OffMap : to;
        var o = new Outlook(from, to, start, end, default, float.PositiveInfinity, default);
        if (o.NoWayOut) return o;
        Space? space = null, parked = null;
        bool needsSpace = NeedsParking && HasSpaces(destination), leaves = NeedsParking && live && !needsSpace && HasSpaces(place);
        if (needsSpace) space = live ? FindSpace(destination, from, kind, place == Residents.Outside, commute) : ExpectSpace(destination, token, from, drove, by);
        else if (leaves) parked = CarOf(token, place);
        // by car they go from or to where the car is parked, and walk between that and the door
        var onFoot = space?.Walk ?? parked?.Walk ?? 0;
        o = o with { From = parked?.Cell ?? from, To = space?.Cell ?? to, Space = space, Parked = parked };
        var drive = o.Road ? by.TravelSeconds(o.From, o.To) + (place == Residents.Outside ? GateWait(from) : 0) : float.PositiveInfinity;
        var drivable = float.IsFinite(drive);
        if (needsSpace && space is null)
        {
            o = o with { NoSpace = drivable };
            drivable = false;
        }
        o = o with { Drivable = drivable };
        // the road looks empty before the rush: commuters go by what it was like last time, or all of them would
        // pick the car every morning and jam it again
        if (commute) drive = Math.Max(drive, remembered - onFoot);
        if (!drivable || leaves && parked is null) drive = float.PositiveInfinity;
        var walk = (commute || NeedsParking) && place >= 0 && destination >= 0 ? _onFootTo.AllTheWay(Door(place, start), Door(destination, end)) : float.PositiveInfinity;
        var rides = RideBetween(Door(place, start), Door(destination, end));
        var parking = (commute ? TripChooser.ParkingSeconds : TripChooser.ShopParkingSeconds) + onFoot;
        var fee = space is { } paid ? FeeFor(paid, destination) : 0;
        // whoever came by car does not leave it behind
        var trip = parked is not null && drivable ? new(ShopMode.Car, drive + parking) : TripChooser.Choose(rides, o.From, o.To, carFree && !NeedsParking, drive, parking, walk, Prices, fee);
        return o with { Rides = rides, Walk = walk, Trip = trip };
    }

    /// <summary>Sends somebody off: a resident, a commuter, or a shopper from outside, whose number is their token.</summary>
    private void StartTrip(SetsOut who)
    {
        var (r, token, place, destination, kind, commute, _, _) = who;
        var known = token >= 0;
        var o = Weigh(who, Traffic.Paths, live: true);
        if (commute && destination >= 0 && destination == People.Job[r]) _parks.Fulfil(token);
        // nobody keeps a space who leaves without the car
        if (o.Parked is null || o.Trip.Mode != ShopMode.Car) _parks.Leave(token);
        if (o.NoWayOut)
        {
            if (known) Life.NoWayOut(r);
            PersonTripEnded(token, true, 0);
            return;
        }
        var trip = o.Trip;
        if (trip.Mode == ShopMode.Car)
        {
            if (o.NoSpace)
            {
                NoSpaceAt(destination, token);
                return;
            }
            if (known) Life.GoesByCar(r, o.Road);
            else ChangedToCar(token);
            if (!o.Road) PersonTripEnded(token, true, 0);
            else if (o.Space is { } space) DriveAndPark(token, space, o.From, destination, kind, place == Residents.Outside, commute, lost: 0);
            else if (o.Parked is { } car) WalkToTheCar(token, car, o.Start, place, destination, kind);
            else _carpool.Join(o.From, o.To, new(token, Lost: 0), kind, comesIn: place == Residents.Outside);
            return;
        }
        if (known) Life.GoesWithoutCar(r, trip.Mode);
        else Outsiders.GoesBy(OutsiderOf(token), trip.Mode);
        var (door, goal) = (Door(place, o.Start), Door(destination, o.End));
        if (trip.Mode == ShopMode.Walk) _footCommute.SetOut(token, o.Start, o.End, _onFootTo.SetOut(door, goal, Clock.PhysicsSeconds), Clock.PhysicsSeconds);
        else Transit.Board(token, door, goal, trip.Ride, Clock.PhysicsSeconds);
        if (known) Life.SetOff(r, commute);
    }

    /// <inheritdoc cref="TripChooser.Choose"/>
    /// <param name="start">Where a ride would start; <paramref name="from"/> is where a car would, -1 for nowhere. Likewise the ends.</param>
    internal TripChoice ChooseTrip(int start, int end, int from, int to, bool carFree, float drive, float parking) => TripChooser.Choose(RideBetween(start, end), from, to, carFree, drive, parking, prices: Prices);

    /// <summary>Finds everybody who is on foot right now, all the way or to, from or between rides.</summary>
    internal void OnFoot(List<OnFoot> into)
    {
        Transit.Walkers(into);
        _footCommute.Walkers(into);
    }

    private RideQuote RideBetween(Footing from, Footing to)
    {
        var o = Transit.Quote(from, to);
        return new(o.Metro, o.ByMetro, o.Bus, o.ByBus, o.Both, o.ByBoth) { MetroFares = o.MetroFares, BusFares = o.BusFares, BothFares = o.BothFares };
    }
}
