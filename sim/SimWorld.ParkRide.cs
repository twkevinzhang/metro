namespace OpenCity.Sim;

/// <summary>A car park where somebody leaves the car on the way to work, to take a bus or a train on from there.</summary>
/// <param name="From">The road cell they drive from; <paramref name="To"/> is the one at the car park.</param>
/// <param name="Trip">The whole way to work.</param>
internal readonly record struct RideLot(Space Lot, int From, int To, TripChoice Trip);

/// <summary>
/// Staff who park and ride: by car to a car park with a stop or a station in walking reach, and on from there. They do so only when it
/// costs less than any other way. After work they take whatever is best back to the car, and drive home.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>
    /// The rides on from each car park to each firm. They are the same for everybody, so they are kept for a while. Those who set out,
    /// those who look for work and those who only look on each have their own, as looking must not change what anybody does.
    /// </summary>
    private sealed class RidesOn(SimWorld w)
    {
        private const int KeptMinutes = 10;

        private readonly Dictionary<(int Lot, int Firm, bool AtRush), TripChoice> _known = [];
        private (int, int, int, int, long, TripPrices) _at;

        public void Forget() => _known.Clear();

        /// <summary>The ride that costs least; <see cref="ShopMode.Car"/> stands for none, and for a car park one can walk from.</summary>
        public TripChoice Best(int lot, int firm, bool atRush)
        {
            var now = (w.CityVersion, w.Buses.StopsVersion, w.Metro.StopsVersion, w.Crossings.Version, w.Clock.Tick / (KeptMinutes * SimClock.TicksPerGameMinute), w.Prices);
            if (now != _at) _known.Clear();
            _at = now;
            if (_known.TryGetValue((lot, firm, atRush), out var ride)) return ride;
            Doorway[] from = w.DoorsOf(lot), to = w.DoorsOf(firm);
            var none = from.Length == 0 || to.Length == 0 || float.IsFinite(w._onFootTo.AllTheWay(from, to));
            return _known[(lot, firm, atRush)] = none ? new(ShopMode.Car, float.PositiveInfinity) : TripChooser.BestRide(w.RideBetween(from, to, atRush), w.Prices);
        }
    }

    private RidesOn? _ridesOn, _ridesSeen;
    private readonly List<(float Least, int Lot, TripChoice Onward)> _rideLots = [];

    /// <summary>The car park that gets somebody to work for the least, in time and money; null when none does.</summary>
    /// <param name="usual">The way they would take otherwise, which it has to beat; null for the best there is, whatever it costs.</param>
    /// <param name="live">They set out now, and go by the spaces there are; others by those they may count on.</param>
    /// <param name="rode">They are known to have come this way last time: if need be to a car park that is full.</param>
    /// <param name="jam">How many times as long as it looks now the drive would take.</param>
    private RideLot? BestRideLot(in SetsOut who, in TripChoice? usual, Pathfinder by, RidesOn rides, bool live, bool rode, float jam = 1)
    {
        var (r, token, home, firm, kind, commute, _, _, remembered) = who;
        if (!commute || !NeedsParking || !HasSpaces(firm)) return null;
        LookAround();
        if (_carParks.Count == 0 || _stations.Count == 0 && Buses.Stops.Count == 0) return null;
        var (outside, prices) = (home == Residents.Outside, Prices);
        var fee = Specs.ParkingFee / 2f;
        var mine = outside ? null : HomeSpace(r, home);
        var doors = outside ? [] : CarDoors(mine?.Place ?? home);
        if (!outside && doors.Length == 0) return null;
        var start = outside ? null : Buildings[mine?.Place ?? home];
        if (mine is not null) fee *= 2;

        // nobody drives faster than this in a straight line: most car parks need no closer look
        _rideLots.Clear();
        foreach (var id in _carParks)
        {
            if (CellOf(id) < 0 || id == mine?.Place || rides.Best(id, firm, atRush: !live) is not { Mode: not ShopMode.Car } rest) continue;
            var cells = start is null ? 0 : Math.Max(0, Buildings[id]!.Cell.ManhattanTo(start.Cell) - 2 * LargestLot);
            _rideLots.Add((rest.Seconds + rest.Money + TripChooser.ParkingSeconds + prices.Worth(fee) + cells * Grid.CellMeters / RoadNetwork.HighwaySpeed, id, rest));
        }
        _rideLots.Sort((a, b) => (a.Least, a.Lot).CompareTo((b.Least, b.Lot)));

        RideLot? best = null;
        var least = usual is { } other ? other.Seconds + other.Money : float.PositiveInfinity;
        Look(full: false);
        if (best is null && rode) Look(full: true);
        return best;

        void Look(bool full)
        {
            foreach (var (atLeast, id, rest) in _rideLots)
            {
                if (atLeast >= least) return;
                var from = outside ? Doors.Street(Traffic.GateFor(CarDoors(id), r, inbound: true, by)) : doors;
                if (from.Length == 0) continue;
                Space? space = new Space(id, 0);
                if (live) space = RoomAt(space.Value, from, kind, outside, staff: true, alone: false);
                else if (!full && !_parks.Expects(id, staff: true) && (token < 0 || _parks.PromisedAt(token) != id && !(rode && _parks.UsualPlace(token) == id))) space = null;
                if (space is null) continue;
                var way = by.Quickest(from, CarDoors(id));
                if (way.From.Cell < 0 || way.To.Cell < 0) continue;
                var trip = TripChooser.ParkRide(way.Seconds * jam + (outside ? GateWait(way.From.Cell) : 0), remembered, rest, fee, prices);
                if (mine is { Walk: var walk }) trip = trip with { Seconds = trip.Seconds + walk };
                if (trip.Seconds + trip.Money is var cost && cost >= least) continue;
                (best, least) = (new(space.Value, way.From.Cell, way.To.Cell, trip), cost);
            }
        }
    }

    /// <summary>Cells across the largest building: doors may be so much nearer to each other than the corners of two buildings.</summary>
    private const int LargestLot = 4;

    // ---- there ----

    /// <summary>Somebody goes on without a car from where it was left, or was to be: on foot or by the best ride. False when there is no way.</summary>
    /// <param name="before">Physics seconds they have been on the way already.</param>
    /// <param name="parked">Their car stands at the car park, so that they are to go back to it.</param>
    private bool GoOn(int token, Doorsteps from, int building, float before, bool parked)
    {
        if (!People.TryResolve(token, out var r) || DoorsOf(building) is not { Length: > 0 } doors) return false;
        var trip = TripChooser.Choose(RideBetween(from, doors), -1, -1, carFree: false, float.PositiveInfinity, 0, _onFootTo.AllTheWay(from, doors), Prices);
        if (trip.Mode == ShopMode.Car) return false;
        Life.GoesWithoutCar(r, parked ? ShopMode.ParkRide : trip.Mode);
        if (trip.Mode == ShopMode.Walk) WalkThere(token, from, doors, before);
        else Transit.Board(token, from, doors, trip.Ride, Clock.PhysicsSeconds, before);
        return true;
    }

    /// <summary>Somebody has parked and is to ride on.</summary>
    private void RidesOnFrom(int token, int lot, Doorsteps from, int building, float before)
    {
        if (!GoOn(token, from, building, before, parked: true)) BackToTheCar(token, lot, from, before);
    }

    /// <summary>The car park was pulled down before they got there: to a space near the firm, or on without the car, or home.</summary>
    private void RideLotGone(int token, int at, int building, float before)
    {
        if (FindSpace(building, Doors.Street(at), KindCar, comesIn: false, staff: true) is { } space)
        {
            ChangedToCar(token);
            DriveAndPark(token, space, at, building, KindCar, comesIn: false, staff: true, before);
        }
        else if (!GoOn(token, at, building, before, parked: false)) NoSpaceAt(building, token);
    }

    /// <summary>Somebody gives up on riding, near enough to the car park to go back for the car.</summary>
    private void BackToTheCar(int token, int lot, Doorsteps from, float before)
    {
        var at = WalkThere(token, from, DoorsOf(lot), before).Cell;
        _toTheCar[token] = (lot, at, BoundFor(token), KindCar, FromHome: false);
    }

    /// <summary>Back at the car on the way to work: they drive there if there is a space by now, and home if not.</summary>
    /// <param name="seconds">Physics seconds since they left home.</param>
    private void DriveFromTheCar(int token, int r, int lot, int at, float seconds)
    {
        var firm = BoundFor(token);
        if (firm < 0)
        {
            _parks.Leave(token);
            PersonTripEnded(token, false, seconds);
            return;
        }
        if (_parks.PlaceOf(token) != lot)
        {
            // it is gone with the car park
            NoSpaceAt(firm, token);
            return;
        }
        if (FindSpace(firm, Doors.Street(at), KindCar, comesIn: false, staff: true) is { } space)
        {
            ChangedToCar(token);
            DriveAndPark(token, space, at, firm, KindCar, comesIn: false, staff: true, seconds, home: lot);
            return;
        }
        _parks.Missed(firm);
        _parks.Leave(token);
        Life.TurnsBack(token);
        var home = People.Home[r];
        var back = DriveHome(token, home);
        var to = home == Residents.Outside ? GateFor(CarDoors(lot), r, inbound: false) : back.Cell;
        if (to < 0) PersonTripEnded(token, true, 0);
        else _carpool.Join(at, to, new(token, seconds, back.Goal), home == Residents.Outside ? KindCommuter : KindCar, comesIn: false, lot: lot, toLot: back.Lot);
    }

    // ---- and back ----

    /// <summary>The way back from work to a car that is too far off to walk to all the way, or where the streets no longer lead there; null when there is none.</summary>
    private TripChoice? WayToTheCar(int firm, int lot)
    {
        Doorway[] from = DoorsOf(firm), to = DoorsOf(lot);
        if (from.Length == 0 || to.Length == 0) return null;
        var trip = TripChooser.Choose(RideBetween(from, to), -1, -1, carFree: false, float.PositiveInfinity, 0, _onFootTo.AllTheWay(from, to), Prices);
        return trip.Mode == ShopMode.Car ? null : trip;
    }

    private void GoToTheCar(int token, int lot, in TripChoice way, int place, int destination, byte kind)
    {
        // to be written down first: they may be there at once
        _toTheCar[token] = (lot, CellOf(lot), destination, kind, FromHome: false);
        if (way.Mode == ShopMode.Walk) WalkThere(token, DoorsOf(place), DoorsOf(lot));
        else Transit.Board(token, DoorsOf(place), DoorsOf(lot), way.Ride, Clock.PhysicsSeconds);
    }

    /// <summary>A ride has got somebody where it was to: to work, home, or to their car.</summary>
    private void OnRideArrived(int token, float seconds)
    {
        if (_toTheCar.ContainsKey(token)) OnWalked(token, seconds);
        else PersonTripEnded(token, false, seconds);
    }

    /// <summary>Somebody who parked and rode is stuck between rides. True when they go back for the car; otherwise they go on like everybody else, without it.</summary>
    /// <param name="to">Where they were to get to, and where they are to go instead.</param>
    private bool StuckParkAndRider(int token, int from, ref int to, double start)
    {
        if (_toTheCar.Remove(token, out var leg))
        {
            // on the way home: the car stays behind, and its space is free
            _parks.Leave(token);
            to = leg.Destination == Residents.Outside ? OffMap : CellOf(leg.Destination);
            return false;
        }
        if (!Life.ParksAndRides(token) || from < 0 || _parks.PlaceOf(token) is not (>= 0 and var lot) || !float.IsFinite(_onFootTo.AllTheWay(from, DoorsOf(lot)))) return false;
        BackToTheCar(token, lot, from, (float)(Clock.PhysicsSeconds - start));
        return true;
    }
}
