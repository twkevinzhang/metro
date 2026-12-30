namespace OpenCity.Sim;

/// <summary>What a trip would take each way, and the way to choose. From and To are the road cells at the doors a car goes by; anybody else picks from all of Start and End.</summary>
internal readonly record struct Outlook(int From, int To, Doorsteps Start, Doorsteps End, RideQuote Rides, float Walk, TripChoice Trip)
{
    public bool NoWayOut => Start.Cell == -1 || End.Cell == -1;
    public bool Road => From >= 0 && To >= 0;
    /// <summary>Whether a car gets from one end to the other: both may be on roads that do not meet.</summary>
    public bool Drivable { get; init; }
    /// <summary>The space they are to have at the other end, where one is needed and there is one.</summary>
    public Space? Space { get; init; }
    /// <summary>Where the car stands that they came in, when they leave a place they drove to.</summary>
    public Space? Parked { get; init; }
    /// <summary>Where the car is kept of somebody who lives on a walkway and leaves home, or goes there.</summary>
    public Space? HomeCar { get; init; }
    /// <summary>They could drive there if only there were a space.</summary>
    public bool NoSpace { get; init; }
    /// <summary>To work: where they would leave the car and ride on, whether or not they choose to.</summary>
    public RideLot? RideLot { get; init; }
    /// <summary>From work: the car park their car stands in that they have to ride to, and the way there.</summary>
    public (int Lot, TripChoice Way)? Back { get; init; }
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

    /// <summary>The two doors that people walk between.</summary>
    internal (Footing From, Footing To) NearestDoors(Doorsteps from, Doorsteps to) => _onFootTo.Nearest(from, to);

    /// <summary>Somebody sets out on foot all the way.</summary>
    /// <param name="before">Physics seconds they have been on the way already.</param>
    /// <returns>Where they will be.</returns>
    private Footing WalkThere(int token, Doorsteps from, Doorsteps to, float before = 0)
    {
        var seconds = _onFootTo.SetOut(from, to, Clock.PhysicsSeconds, out var left, out var reached);
        _footCommute.SetOut(token, left, reached, seconds, Clock.PhysicsSeconds, before);
        return reached;
    }

    /// <summary>What a trip would take each way, and the way somebody would choose.</summary>
    /// <param name="by">The ways to drive: <see cref="Traffic.Paths"/> for those who set out, others for those who only look on.</param>
    /// <param name="live">They set out now, and go by the spaces there are; others by those they may count on.</param>
    /// <param name="drove">For those who only look on: they are known to have driven there last time.</param>
    /// <param name="rode">The same of those who left the car at a car park and rode on.</param>
    internal Outlook Weigh(SetsOut who, Pathfinder by, bool live, bool drove = false, bool rode = false)
    {
        var (r, token, place, destination, kind, commute, carFree, remembered, _) = who;
        // on a walkway the car is kept at a car park, for which they pay
        var leavesFrom = token >= 0 ? HomeSpace(r, place) : null;
        var kept = leavesFrom ?? (token >= 0 ? HomeSpace(r, destination) : null);
        Doorway[] from = CarDoors(leavesFrom?.Place ?? place), to = CarDoors(leavesFrom is null && kept is { } at ? at.Place : destination);
        if (place == Residents.Outside) from = Doors.Street(Traffic.GateFor(to.Length > 0 ? to : CarsGetTo(destination), r, inbound: true, by));
        else if (destination == Residents.Outside) to = Doors.Street(Traffic.GateFor(from.Length > 0 ? from : CarsGetTo(place), r, inbound: false, by));
        // by transit, an end outside is not a gate but any portal
        Doorsteps start = place == Residents.Outside ? OffMap : DoorsOf(place), end = destination == Residents.Outside ? OffMap : DoorsOf(destination);
        var o = new Outlook(-1, -1, start, end, default, float.PositiveInfinity, default);
        if (o.NoWayOut) return o;
        Space? space = null, parked = null;
        bool needsSpace = NeedsParking && HasSpaces(destination), leaves = NeedsParking && live && !(needsSpace && commute) && HasSpaces(place);
        if (leaves) parked = CarOf(token, place);
        if (needsSpace) space = live ? FindSpace(destination, parked is { } mine ? CarDoors(mine.Place) : from, kind, place == Residents.Outside, commute) : ExpectSpace(destination, token, from, drove, by);
        // by car they go from or to where the car is parked, and walk between that and the door
        var onFoot = (space?.Walk ?? 0) + (parked?.Walk ?? 0) + (kept?.Walk ?? 0);
        var way = by.Quickest(parked is { } car ? CarDoors(car.Place) : from, space is { } free ? CarDoors(free.Place) : to);
        o = o with { From = way.From.Cell, To = way.To.Cell, Space = space, Parked = parked, HomeCar = kept };
        var drive = o.Road ? way.Seconds + (place == Residents.Outside ? GateWait(o.From) : 0) : float.PositiveInfinity;
        var drivable = float.IsFinite(drive);
        if (needsSpace && space is null)
        {
            // to a place on a walkway nobody drives all the way: what is missing is a space near it
            o = o with { NoSpace = drivable || to.Length == 0 && from.Length > 0 };
            drivable = false;
        }
        o = o with { Drivable = drivable };
        // the road looks empty before the rush: commuters go by what it was like last time, or all of them would
        // pick the car every morning and jam it again
        if (commute) drive = Math.Max(drive, remembered - onFoot);
        if (!drivable || leaves && parked is null) drive = float.PositiveInfinity;
        var walk = (commute || NeedsParking) && place >= 0 && destination >= 0 ? _onFootTo.AllTheWay(start, end) : float.PositiveInfinity;
        // by night the buses are few, but nobody goes to work then
        var rides = RideBetween(start, end, atRush: commute && !live);
        var parking = (commute ? TripChooser.ParkingSeconds : TripChooser.ShopParkingSeconds) + onFoot;
        var fee = (space is { } paid ? FeeFor(paid, destination) : 0) + (kept is null ? 0 : Specs.ParkingFee / 2f);
        // whoever came by car does not leave it behind
        var trip = parked is not null && drivable ? new(ShopMode.Car, drive + parking) : TripChooser.Choose(rides, o.From, o.To, carFree && !NeedsParking, drive, parking, walk, Prices, fee);
        if (commute && leaves && parked is null && _parks.PlaceOf(token) is >= 0 and var far && CellOf(far) >= 0 && WayToTheCar(place, far) is { } back)
            return o with { Rides = rides, Walk = walk, Trip = new(ShopMode.ParkRide, back.Seconds, back.Ride, back.Money), Back = (far, back) };
        if (BestRideLot(who, live ? trip : null, by, live ? _ridesOn ??= new(this) : _ridesSeen ??= new(this), live, rode) is { } lot)
        {
            o = o with { RideLot = lot };
            if (lot.Trip.Beats(trip)) trip = lot.Trip;
        }
        return o with { Rides = rides, Walk = walk, Trip = trip };
    }

    /// <summary>Sends somebody off: a resident, a commuter, or a shopper from outside, whose number is their token.</summary>
    private void StartTrip(SetsOut who)
    {
        var (r, token, place, destination, kind, commute, _, _, _) = who;
        var known = token >= 0;
        var o = Weigh(who, Traffic.Paths, live: true);
        if (commute && destination >= 0 && destination == People.Job[r]) _parks.Fulfil(token);
        // nobody keeps a space who leaves without the car
        if (o.Back is null && (o.Parked is null || o.Trip.Mode != ShopMode.Car)) _parks.Leave(token);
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
            else if (o.HomeCar is { } mine && destination >= 0 && HasSpaces(destination)) WalkFromHome(token, mine, place, destination, kind);
            // from work to a mall
            else if (o is { Space: not null, Parked: { } own }) WalkToTheCar(token, own, place, destination, kind);
            else if (o.Space is { } space) DriveAndPark(token, space, o.From, destination, kind, place == Residents.Outside, commute, lost: 0, home: place);
            else if (o.Parked is { } car) WalkToTheCar(token, car, place, destination, kind);
            else _carpool.Join(o.From, o.To, new(token, Lost: 0, o.HomeCar is null ? -1 : destination), kind, comesIn: place == Residents.Outside, fromLot: place, toLot: o.HomeCar?.Place ?? destination);
            return;
        }
        if (trip.Mode == ShopMode.ParkRide)
        {
            // nobody but staff does. What the drive alone takes is not known afterwards
            Life.GoesWithoutCar(r, trip.Mode);
            Life.SetOff(r, commute);
            if (o.Back is var (car, way)) GoToTheCar(token, car, way, place, destination, kind);
            else if (o.HomeCar is { } mine) WalkFromHome(token, mine, place, destination, kind);
            else if (o.RideLot is { } at) DriveAndPark(token, at.Lot, at.From, destination, kind, place == Residents.Outside, staff: true, lost: 0, home: place, rides: true);
            return;
        }
        if (known) Life.GoesWithoutCar(r, trip.Mode);
        else Outsiders.GoesBy(OutsiderOf(token), trip.Mode);
        if (trip.Mode == ShopMode.Walk) WalkThere(token, o.Start, o.End);
        else Transit.Board(token, o.Start, o.End, trip.Ride, Clock.PhysicsSeconds);
        if (known) Life.SetOff(r, commute);
    }

    /// <inheritdoc cref="TripChooser.Choose"/>
    /// <param name="start">Where a ride would start; <paramref name="from"/> is where a car would, -1 for nowhere. Likewise the ends.</param>
    internal TripChoice ChooseTrip(Doorsteps start, Doorsteps end, int from, int to, bool carFree, float drive, float parking) => TripChooser.Choose(RideBetween(start, end), from, to, carFree, drive, parking, prices: Prices);

    /// <summary>Finds everybody who is on foot right now, all the way or to, from or between rides.</summary>
    internal void OnFoot(List<OnFoot> into)
    {
        Transit.Walkers(into);
        _footCommute.Walkers(into);
    }

    /// <param name="atRush">By the buses of the rush hours, for those who think about their way to work; otherwise by those that run now.</param>
    private RideQuote RideBetween(Doorsteps from, Doorsteps to, bool atRush = false)
    {
        var o = Transit.Quote(from, to, atRush);
        return new(o.Metro, o.ByMetro, o.Bus, o.ByBus, o.Both, o.ByBoth) { MetroFares = o.MetroFares, BusFares = o.BusFares, BothFares = o.BothFares };
    }
}
