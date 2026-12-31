namespace OpenCity.Sim;

/// <summary>A space for a car.</summary>
/// <param name="Place">The building it is at: the one they go to, or a car park near it.</param>
/// <param name="Walk">Physics seconds on foot between that and where they go to or come from, by the doors that are nearest.</param>
/// <param name="Car">The car to get into that is going there anyway, by its number in <see cref="CarParks"/>; -1 when it takes a space of its own.</param>
internal readonly record struct Space(int Place, float Walk, int Car = -1);

/// <summary>
/// Where people leave their cars. Whoever wants to drive to a building needs a space there, or at a car park they can walk from; nobody
/// sets out without one. Who has which is kept by <see cref="CarParks"/>.
/// </summary>
public sealed partial class SimWorld
{
    private readonly CarParks _parks;
    internal CarParks Parks => _parks;
    private readonly List<int> _carParks = [], _stations = [];
    private int _carParksLookedAt = -1;

    /// <summary>
    /// Whether people need a space to drive somewhere, as they do in every city. Only one loaded from a save that knows of no spaces goes on
    /// without until the next midnight, when the cars are at home: until then everybody parks at the door, and three in ten have no car.
    /// </summary>
    public bool NeedsParking { get; private set; } = true;

    private void ParkingDaily()
    {
        if (!NeedsParking)
        {
            NeedsParking = true;
            return;
        }
        _parks.DayEnds();
        _parks.Release(token => People.TryResolve(token, out var r) && People.Job[r] >= 0);
    }

    /// <summary>What the cars paid that stopped at car parks yesterday, or are kept there by people from around. The spaces a building has of its own are free.</summary>
    private long ParkingFees()
    {
        long cars = 0;
        foreach (var b in Buildings)
            if (b is not null && Specs.IsCarPark(b.Kind)) cars += _parks.Report(b.Id).StoppedYesterday + HomeCarsAt(b.Id);
        return cars * Specs.ParkingFee;
    }

    /// <summary>Those who walk to where their car is parked, the road cell at the door they get to, and what they do then.</summary>
    private readonly Dictionary<int, (int Place, int Cell, int Destination, byte Kind, bool FromHome)> _toTheCar = [];
    /// <summary>For tests: how many are on the way to where their car is parked.</summary>
    internal int WalkingToCars => _toTheCar.Count;

    /// <summary>The spaces at a building: a car park's, or the few every other one has of its own. None at homes, where nobody has to look for one.</summary>
    public Spaces SpacesOf(int id)
    {
        if (id < 0 || id >= Buildings.Count || Buildings[id] is not { Abandoned: false } b) return default;
        if (Specs.IsCarPark(b.Kind)) return b.AccessCell < 0 ? default : b.Kind == BuildingKind.CarPark ? new(Specs.CarParkSpaces, Specs.CarParkSpaces) : new(Specs.ParkingGarageSpaces, Specs.ParkingGarageSpaces);
        // on a walkway nobody drives up to them
        if (Doors.OnlyOnFoot(b.Doors)) return default;
        if (b.IsMall) return new(Specs.OwnSpaces + Specs.MallCustomerSpaces, Specs.OwnSpaces);
        return b.Kind == BuildingKind.Zoned ? b.Zone == ZoneType.Residential ? default : new(Specs.OwnSpaces, Specs.OwnSpaces)
            : Specs.IsPark(b.Kind) || b.Kind == BuildingKind.NightMarket ? new(Specs.OwnSpaces, Specs.OwnSpaces) : default;
    }

    public ParkingReport ParkingOf(int id) => _parks.Report(id);

    /// <summary>Whether people need a space to drive to a place: everywhere but home and out of town.</summary>
    private bool HasSpaces(int place) => place >= 0 && place < Buildings.Count && Buildings[place] is { Kind: not BuildingKind.Airport } b && (b.Kind != BuildingKind.Zoned || b.Zone != ZoneType.Residential);

    /// <summary>Notes where the car parks and stations are, once for every change to the city.</summary>
    private void LookAround()
    {
        if (_carParksLookedAt == CityVersion) return;
        _carParksLookedAt = CityVersion;
        _carParks.Clear();
        _stations.Clear();
        foreach (var b in Buildings)
            if (b is null) continue;
            else if (Specs.IsCarPark(b.Kind)) _carParks.Add(b.Id);
            else if (b.Kind == BuildingKind.MetroStation) _stations.Add(b.Id);
    }

    /// <summary>The car parks one can walk from to a building, whether or not they have room.</summary>
    internal IEnumerable<Space> CarParksNear(int building)
    {
        LookAround();
        var doors = DoorsOf(building);
        if (_carParks.Count == 0 || doors.Length == 0) yield break;
        foreach (var id in _carParks)
            if (_onFootTo.AllTheWay(DoorsOf(id), doors) is var walk && float.IsFinite(walk)) yield return new(id, walk);
    }

    /// <summary>The doors that cars go to or come from for a building: its own, or on a walkway those of the car parks around.</summary>
    private Doorway[] CarsGetTo(int building)
    {
        var own = CarDoors(building);
        if (own.Length > 0 || Roads.WalkwayCells == 0) return own;
        return [.. CarParksNear(building).SelectMany(p => CarDoors(p.Place))];
    }

    /// <summary>The space somebody gets who sets out now: at the building itself, or else at the car park that gets them there soonest. Null when there is none.</summary>
    /// <param name="from">The doors they can drive from.</param>
    /// <param name="staff">They work there.</param>
    /// <param name="alone">They get into nobody else's car.</param>
    private Space? FindSpace(int building, Doorway[] from, byte kind, bool comesIn, bool staff, bool alone = false)
    {
        if (CellOf(building) < 0 || from.Length == 0) return null;
        if (RoomAt(new(building, 0), from, kind, comesIn, staff, alone) is { } own) return own;
        Space? best = null;
        var soonest = float.PositiveInfinity;
        foreach (var near in CarParksNear(building))
        {
            if (RoomAt(near, from, kind, comesIn, staff, alone) is not { } space) continue;
            var seconds = Traffic.Paths.Seconds(from, CarDoors(near.Place)) + near.Walk;
            if (best is null || seconds < soonest) (best, soonest) = (space, seconds);
        }
        return best;
    }

    /// <summary>A space at one place for somebody who sets out now, in a car that is going there anyway if there is one; null when it is full.</summary>
    private Space? RoomAt(Space s, Doorway[] from, byte kind, bool comesIn, bool staff, bool alone)
    {
        if (!alone)
            foreach (var door in from)
                if (_carpool.CarTo(door.Cell, kind, comesIn, s.Place) is >= 0 and var car && _parks.Holds(car, s.Place)) return s with { Car = car };
        return _parks.HasRoom(s.Place, staff) ? s : null;
    }

    /// <summary>
    /// The space somebody may count on who thinks of driving to work, or did: going by how full it was yesterday, for at night there are
    /// spaces everywhere. Whoever has one there already goes on having it.
    /// </summary>
    /// <param name="token">Who it is, below 0 for nobody in particular.</param>
    /// <param name="drove">They are known to have driven there last time.</param>
    private Space? ExpectSpace(int building, int token, Doorway[] from, bool drove, Pathfinder by)
    {
        if (CellOf(building) < 0 || from.Length == 0) return null;
        var own = new Space(building, 0);
        var mine = token < 0 ? -1 : _parks.PromisedAt(token) is >= 0 and var promised ? promised : drove ? _parks.UsualPlace(token) : -1;
        if (mine == building) return own;
        if (mine >= 0)
            foreach (var near in CarParksNear(building))
                if (near.Place == mine) return near;
        if (_parks.Expects(building, staff: true)) return own;
        Space? best = null;
        var soonest = float.PositiveInfinity;
        foreach (var near in CarParksNear(building))
        {
            if (!_parks.Expects(near.Place, staff: true)) continue;
            var seconds = by.Seconds(from, CarDoors(near.Place)) + near.Walk;
            if (best is null || seconds < soonest) (best, soonest) = (near, seconds);
        }
        return best ?? (drove ? CarParksNear(building).OrderBy(s => s.Walk).Cast<Space?>().FirstOrDefault() ?? own : null);
    }

    /// <summary>Whether somebody at home could get to a mall or a park right now: on foot, by a ride, or by car as there is a space.</summary>
    private bool GetsTo(int resident, int home, int building, byte kind)
    {
        Doorway[] door = DoorsOf(home), goal = DoorsOf(building);
        if (door.Length == 0 || goal.Length == 0) return false;
        if (FindSpace(building, CarsLeave(resident, home), kind, comesIn: false, staff: false) is not null) return true;
        if (float.IsFinite(_onFootTo.AllTheWay(door, goal))) return true;
        var rides = RideBetween(door, goal);
        return float.IsFinite(Math.Min(Math.Min(rides.Metro, rides.Bus), rides.Both));
    }

    /// <summary>Somebody wanted to go to a mall or a park and could not: when they would have driven had there been a space, that is told there, even if they go to another one instead.</summary>
    private void KeptAway(int resident, int home, int building)
    {
        if (CarsGetTo(building) is { Length: > 0 } doors && float.IsFinite(Traffic.Paths.Seconds(CarsLeave(resident, home), doors))) _parks.Missed(building);
    }

    // ---- visitors of a park who come by car of an afternoon ----

    /// <summary>Such a visitor's car among all the others: those of residents are numbered from 0 up.</summary>
    private static int VisitorCar(int trip) => ~trip;

    /// <summary>A visitor sets out from home for a park: the road cell they drive to and the building there. -1 when there is no space, and they stay at home.</summary>
    private (int Cell, int Lot) VisitorComes(int trip, int park, int home)
    {
        if (CarDoors(home).Length == 0) return (-1, -1);
        if (!NeedsParking) return (CellOf(park), park);
        if (FindSpace(park, CarDoors(home), VehicleKinds.Visitor, comesIn: false, staff: false, alone: true) is not { } space)
        {
            _parks.Missed(park);
            return (-1, -1);
        }
        _parks.Board(_parks.Take(space.Place, staff: false), VisitorCar(trip));
        return (CellOf(space.Place), space.Place);
    }

    /// <summary>The visitor who came on this trip leaves, or never got there: where their car is.</summary>
    private (int Cell, int Lot) VisitorLeaves(int trip, int park)
    {
        var at = _parks.PlaceOf(VisitorCar(trip));
        _parks.Leave(VisitorCar(trip));
        return CellOf(at) is >= 0 and var cell ? (cell, at) : (CellOf(park), park);
    }

    /// <summary>The car somebody came in, and the way to it from the door of where they are now; null when they did not drive, or cannot get to it.</summary>
    private Space? CarOf(int token, int place)
    {
        var at = _parks.PlaceOf(token);
        if (at < 0 || CellOf(at) < 0) return null;
        if (at == place) return new(at, 0);
        var walk = _onFootTo.AllTheWay(DoorsOf(place), DoorsOf(at));
        return float.IsFinite(walk) ? new(at, walk) : null;
    }

    // ---- there ----

    /// <summary>Takes the space and sends them off to it.</summary>
    /// <param name="home">The building they come out of, or -1.</param>
    /// <param name="rides">They take a bus or a train on from there.</param>
    private void DriveAndPark(int token, in Space space, int from, int building, byte kind, bool comesIn, bool staff, float lost, int home = -1, bool rides = false)
    {
        var car = space.Car >= 0 ? space.Car : _parks.Take(space.Place, staff);
        _parks.Board(car, token, rides);
        _carpool.Join(from, CellOf(space.Place), new(token, lost, building), kind, comesIn, car, space.Place, fromLot: home, toLot: space.Place);
    }

    /// <summary>Somebody could only have driven, and there is no space: they do not set out.</summary>
    private void NoSpaceAt(int building, int token)
    {
        _parks.Leave(token);
        _parks.Missed(building);
        Life.StaysHome(token);
        // whoever was not on the way to work is home again too; for those who were, nothing is left to end
        if (BoundFor(token) >= 0) PersonTripEnded(token, true, 0);
    }

    /// <summary>Somebody has waited long enough for a train or a bus, or it goes no longer: they drive if there is a space, and are home again if not.</summary>
    private void DriveOnAndPark(int token, int from, double start)
    {
        var building = BoundFor(token);
        var comesIn = from == OffMap;
        var kind = comesIn ? KindCommuter : KindCar;
        if (comesIn) from = GateFor(CarsGetTo(building), token, inbound: true);
        var staff = Life.IsOnTheWayToWork(token);
        if (from < 0 || FindSpace(building, Doors.Street(from), kind, comesIn, staff) is not { } space)
        {
            NoSpaceAt(building, token);
            return;
        }
        ChangedToCar(token);
        DriveAndPark(token, space, from, building, kind, comesIn, staff, (float)(Clock.PhysicsSeconds - start));
    }

    /// <summary>A car is where it was to be parked: who was in it walks on to where they are going.</summary>
    private void ParkedThere(in PartyThere there, bool failed, float travel)
    {
        // when the space went while they were on the way, those in the car look for another one together
        int car = -1, place = -1;
        foreach (var (token, lost, building) in there.Riders)
        {
            var seconds = travel + lost;
            if (failed || BoundFor(token) != building || building < 0)
            {
                _parks.Leave(token);
                PersonTripEnded(token, failed, seconds);
                continue;
            }
            var at = _parks.PlaceOf(token);
            if (Life.ParksAndRides(token))
            {
                if (at < 0) RideLotGone(token, there.To, building, seconds);
                else RidesOnFrom(token, at, DoorsOf(at) is var ways && ways.At(there.To) ? ways : there.To, building, seconds);
                continue;
            }
            if (at < 0 && NeedsParking)
            {
                if (!_parks.Holds(car, place) || place != building && !CarParksNear(building).Any(s => s.Place == place))
                {
                    var staff = Life.IsOnTheWayToWork(token);
                    if (FindSpace(building, Doors.Street(there.To), KindCar, false, staff, alone: true) is not { } space)
                    {
                        NoSpaceAt(building, token);
                        continue;
                    }
                    (place, car) = (space.Place, _parks.Take(space.Place, staff));
                }
                _parks.Board(car, token);
                at = place;
            }
            // parked at the door, unless that is somewhere else by now
            if (!NeedsParking || at == building && DoorsOf(building).At(there.To))
            {
                PersonTripEnded(token, false, seconds);
                continue;
            }
            Doorsteps from = DoorsOf(at) is var doors && doors.At(there.To) ? doors : there.To, door = DoorsOf(building);
            if (!float.IsFinite(_onFootTo.AllTheWay(from, door)))
            {
                NoSpaceAt(building, token);
                continue;
            }
            WalkThere(token, from, door, seconds);
        }
    }

    // ---- and back ----

    /// <summary>Somebody leaves by the car they came in: on foot to where it is parked first.</summary>
    private void WalkToTheCar(int token, in Space car, int place, int destination, byte kind)
    {
        var at = car.Place == place ? CellOf(place) : WalkThere(token, DoorsOf(place), DoorsOf(car.Place)).Cell;
        _toTheCar[token] = (car.Place, at, destination, kind, FromHome: false);
        if (car.Place == place) OnWalked(token, 0);
    }

    /// <summary>Somebody has walked as far as they were going to: all the way, or to their car.</summary>
    private void OnWalked(int token, float seconds)
    {
        if (!_toTheCar.Remove(token, out var leg))
        {
            PersonTripEnded(token, false, seconds);
            return;
        }
        if (!People.TryResolve(token, out var r) && token >= 0) return;
        if (leg.FromHome)
        {
            DriveFromHome(token, r, leg.Place, leg.Cell, leg.Kind, seconds);
            return;
        }
        if (token >= 0 && Life.IsOnTheWayToWork(token))
        {
            DriveFromTheCar(token, r, leg.Place, leg.Cell, seconds);
            return;
        }
        if (token >= 0 && leg.Destination >= 0 && BoundFor(token) == leg.Destination)
        {
            DriveToTheMall(token, r, leg.Place, leg.Cell, leg.Destination, leg.Kind, seconds);
            return;
        }
        var there = _parks.PlaceOf(token) == leg.Place;
        _parks.Leave(token);
        // the way out may have gone while they were walking
        var home = DriveHome(token, leg.Destination);
        var to = leg.Destination == Residents.Outside ? GateFor(there && CarDoors(leg.Place) is { Length: > 0 } doors ? doors : Doors.Street(leg.Cell), token >= 0 ? r : token, inbound: false) : home.Cell;
        if (!there && NeedsParking)
        {
            // the car is gone with the car park
            Doorsteps from = leg.Cell, end = leg.Destination == Residents.Outside ? OffMap : DoorsOf(leg.Destination);
            var walk = leg.Destination >= 0 ? _onFootTo.AllTheWay(from, end) : float.PositiveInfinity;
            var trip = TripChooser.Choose(RideBetween(from, end), leg.Cell, to, carFree: false, float.PositiveInfinity, 0, walk, Prices);
            if (trip.Mode != ShopMode.Car)
            {
                if (token >= 0) Life.GoesWithoutCar(r, trip.Mode);
                if (trip.Mode == ShopMode.Walk) WalkThere(token, from, end, seconds);
                else Transit.Board(token, from, end, trip.Ride, Clock.PhysicsSeconds);
                if (token >= 0) Life.SetOff(r, commute: false);
                return;
            }
        }
        if (to < 0) PersonTripEnded(token, true, 0);
        else _carpool.Join(leg.Cell, to, new(token, seconds, home.Goal), leg.Kind, comesIn: false, lot: there ? leg.Place : -1, toLot: home.Lot);
    }

    /// <summary>At the car after work, on the way to a mall: they drive there if there is still a space, and home if not.</summary>
    private void DriveToTheMall(int token, int r, int lot, int at, int mall, byte kind, float seconds)
    {
        if (_parks.PlaceOf(token) != lot)
        {
            // it is gone with the car park
            NoSpaceAt(mall, token);
            return;
        }
        if (FindSpace(mall, Doors.Street(at), kind, comesIn: false, staff: false) is { } space)
        {
            _parks.Leave(token);
            DriveAndPark(token, space, at, mall, kind, comesIn: false, staff: false, seconds, home: lot);
            return;
        }
        _parks.Missed(mall);
        _parks.Leave(token);
        Life.TurnsBackFromMall(token);
        var to = GateFor(CarDoors(lot), r, inbound: false);
        if (to < 0) PersonTripEnded(token, true, 0);
        else _carpool.Join(at, to, new(token, seconds), kind, comesIn: false, lot: lot, toLot: Residents.Outside);
    }

    // ---- saves ----

    internal int[]? CaptureParking(int id) => _parks.DaysOf(id) is { } d
        ? [d.Peak, d.StaffPeak, d.Stopped, d.Missed, d.PeakYesterday, d.StaffPeakYesterday, d.StoppedYesterday, d.MissedYesterday, d.Rode, d.RodeYesterday] : null;

    /// <summary>Where somebody's car is who is kept as being at work, or where one is to be who starts a new job.</summary>
    internal (int? Space, int? Car) SpaceToKeep(in SavedResident who)
    {
        if (!NeedsParking || !People.TryResolve(who.Token, out var r)) return default;
        if (who.State == ResidentState.Home) return (_parks.PromisedAt(who.Token) is >= 0 and var promised ? promised : null, null);
        if (_parks.PlaceOf(who.Token) is >= 0 and var place) return (place, _parks.CarOf(who.Token));
        // on the way home in it, and back at work after loading
        return (People.State[r] == ResidentState.ToHome && People.WorkRide[r] is ShopMode.Car or ShopMode.ParkRide && _parks.UsualPlace(who.Token) is >= 0 and var usual ? usual : null, null);
    }

    /// <summary>Where somebody parks to go to work. Without it everybody who drives would seem to have no space of their own any more, and look for another job.</summary>
    internal int? UsualSpaceToKeep(in SavedResident who) => NeedsParking && _parks.UsualPlace(who.Token) is >= 0 and var usual ? usual : null;

    /// <summary>The building a resident last parked at to go to work, or -1.</summary>
    internal int UsualSpace(int r) => _parks.UsualPlace(People.Token(r));

    /// <param name="tokens">Of the residents, in the order they were kept in.</param>
    private void RestoreParking(SaveGame.Data d, List<int> tokens)
    {
        NeedsParking = d.Parking;
        if (!NeedsParking) return;
        bool Stands(int place) => place >= 0 && place < Buildings.Count && Buildings[place] is not null;
        for (var i = 0; i < tokens.Count; i++)
            if (d.Residents[i] is { HomeCar: { } kept, Home: >= 0 and var home } && Stands(kept)) _homeCars[tokens[i]] = (home, kept);
        CountHomeCars();
        for (var i = 0; i < tokens.Count; i++)
            if (d.Residents[i] is { Usual: { } usual } && Stands(usual)) _parks.RestoreUsual(usual, tokens[i]);
        for (var i = 0; i < tokens.Count; i++)
            if (d.Residents[i] is { Space: { } place } r && Stands(place))
            {
                if ((ResidentState)r.State == ResidentState.Home) _parks.Promise(place, tokens[i]);
                else if (r.Car is >= 0 and var car) _parks.Restore(car, place, staff: true, tokens[i]);
            }
        // who shared a car with whom on the way home is not known any more: as many to a car as fit in
        var filling = new Dictionary<int, (int Car, int Seats)>();
        for (var i = 0; i < tokens.Count; i++)
        {
            if (d.Residents[i] is not { Space: { } place, Car: null } r || (ResidentState)r.State == ResidentState.Home || !Stands(place)) continue;
            var (car, seats) = filling.GetValueOrDefault(place);
            if (seats == 0) (car, seats) = (_parks.Take(place, staff: true), Tuning.Carpool.Seats);
            filling[place] = (car, seats - 1);
            if (car >= 0) _parks.Board(car, tokens[i]);
        }
        foreach (var b in d.Buildings)
            if (b.Parking is { Length: 8 or 10 } n) _parks.RestoreDays(b.Id, new(n[0], n[1], n[2], n[3], n[4], n[5], n[6], n[7], n.ElementAtOrDefault(8), n.ElementAtOrDefault(9)));
    }
}
