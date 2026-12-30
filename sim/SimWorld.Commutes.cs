namespace OpenCity.Sim;

public sealed partial class SimWorld
{
    private Commutes _commutes = null!;
    /// <summary>For tests: what people who look for work are told right now.</summary>
    internal ICommutes AskAboutCommutes()
    {
        _commutes.Forget();
        return _commutes;
    }

    /// <summary>
    /// Tells people who look for work what the way there would be like. Many ask at once, so what the ways take is kept
    /// until <see cref="Forget"/>, and only the choice between them is made for each.
    /// </summary>
    private sealed class Commutes(SimWorld w) : ICommutes
    {
        private const float MinutesPerSecond = (float)SimClock.CalendarPerPhysics / 60;

        private readonly record struct Ways(int From, int To, float Drive, RideQuote Rides, float Walk);

        private readonly Dictionary<(int Home, int Firm), Ways> _ways = [];
        private readonly Dictionary<int, List<RideEnd>> _rides = [];
        /// <summary>Physics seconds at the wheel from a home to a car park.</summary>
        private readonly Dictionary<(int Home, int CarPark), float> _drives = [];

        private readonly Dictionary<int, (int Gate, RideQuote Rides)> _waysIn = [];
        private readonly RidesOn _ridesOn = new(w);
        private static readonly RideQuote NoRides = new(float.PositiveInfinity, default, float.PositiveInfinity, default, float.PositiveInfinity, default);

        public void Forget()
        {
            _waysIn.Clear();
            _ways.Clear();
            _rides.Clear();
            _drives.Clear();
            _ridesOn.Forget();
        }

        public bool CountsSpaces => w.NeedsParking;
        public int WalkCells => w._onFootTo.Most(ResidentSpecs.WalkCells);

        public bool MayDriveTo(int firm) => w.SpaceNear(firm) || ParksAndRidesTo(firm);

        /// <summary>Whether somebody new could leave the car somewhere and ride on to a firm.</summary>
        private bool ParksAndRidesTo(int firm)
        {
            w.LookAround();
            foreach (var lot in w._carParks)
                if (w._parks.Expects(lot, staff: true) && _ridesOn.Best(lot, firm, atRush: true).Mode != ShopMode.Car) return true;
            return false;
        }

        /// <param name="resident">Whoever asks, or the firm for somebody new from outside: those who come from there share out the gates.</param>
        private RideLot? ParkRide(int resident, int token, int home, int firm, in TripChoice? usual, bool rode, float jam = 1) =>
            w.BestRideLot(new(resident, token, home, firm, home == Residents.Outside ? KindCommuter : KindCar, Commute: true, CarFree: false, RememberedDrive: 0), usual, w.Traffic.Paths, _ridesOn, live: false, rode, jam);

        private bool RidesTo(int resident, int firm) => w.People.Job[resident] == firm && w.People.WorkRide[resident] == ShopMode.ParkRide;

        public void Took(int resident, int firm, ShopMode by)
        {
            if (!w.NeedsParking) return;
            var token = w.People.Token(resident);
            w._parks.Fulfil(token);
            var home = w.People.Home[resident];
            var from = home >= 0 ? w.CarsLeave(resident, home) : Doors.Street(w.GateFor(w.CarsGetTo(firm), token, inbound: true));
            if (by == ShopMode.Car && w.ExpectSpace(firm, token, from, drove: false, w.Traffic.Paths) is { } space) w._parks.Promise(space.Place, token);
            else if (by == ShopMode.ParkRide && ParkRide(resident, token, home, firm, null, rode: false) is { } on) w._parks.Promise(on.Lot.Place, token);
        }

        public CommuteChoice? ComesFromOutside(int firm)
        {
            var (gate, rides) = WayIn(firm);
            var to = w.CellOf(firm);
            if (to < 0) return null;
            float drive = float.PositiveInfinity, onFoot = 0, fee = 0;
            if (gate >= 0)
            {
                if (!w.NeedsParking) drive = w.Traffic.Paths.Seconds(Doors.Street(gate), w.CarDoors(firm)) + w.GateWait(gate);
                else if (w.ExpectSpace(firm, -1, Doors.Street(gate), drove: false, w.Traffic.Paths) is { } space)
                    (drive, onFoot, fee) = (w.Traffic.Paths.Seconds(Doors.Street(gate), w.CarDoors(space.Place)) + w.GateWait(gate), space.Walk, FeeFor(space, firm));
            }
            var way = TripChooser.Choose(rides, gate, to, false, drive, TripChooser.ParkingSeconds + onFoot, prices: w.Prices, fee: fee);
            if (ParkRide(firm, -1, Residents.Outside, firm, way, rode: false) is { } on) way = on.Trip;
            return float.IsFinite(way.Seconds) ? new(way.Mode, way.Seconds * MinutesPerSecond, way.Money * MinutesPerSecond) : null;
        }

        /// <summary>The gate and the rides there are for whoever works at a firm and lives outside.</summary>
        private (int Gate, RideQuote Rides) WayIn(int firm)
        {
            if (_waysIn.TryGetValue(firm, out var known)) return known;
            var doors = w.DoorsOf(firm);
            return _waysIn[firm] = (w.GateFor(w.CarsGetTo(firm), firm, inbound: true), doors.Length == 0 ? NoRides : w.RideBetween(OffMap, doors, atRush: true));
        }

        /// <summary>Whether somebody drives to a firm as it is, as far as is known.</summary>
        private bool DrivesTo(int resident, int firm) =>
            w.People.Job[resident] == firm && (w.People.WorkRide[resident] is ShopMode.Car || w.People.WorkRide[resident] is null && w.People.LastDrive[resident] > 0);

        public CommuteChoice Choose(int resident, int home, int firm, bool carFree, float jam)
        {
            var o = Between(home, firm);
            if (w.NeedsParking)
            {
                float drive = float.PositiveInfinity, onFoot = 0, fee = 0;
                var kept = w.HomeSpace(resident, home);
                var start = kept?.Place ?? home;
                if (w.ExpectSpace(firm, w.People.Token(resident), w.CarDoors(start), DrivesTo(resident, firm), w.Traffic.Paths) is { } space)
                    (drive, onFoot, fee) = ((space.Place == firm && kept is null ? o.Drive : DriveTo(start, space)) * jam, space.Walk + (kept?.Walk ?? 0), FeeFor(space, firm) + (kept is null ? 0 : Specs.ParkingFee / 2f));
                var way = TripChooser.Choose(o.Rides, o.From, o.To, false, drive, TripChooser.ParkingSeconds + onFoot, o.Walk, w.Prices, fee);
                if (ParkRide(resident, w.People.Token(resident), home, firm, way, RidesTo(resident, firm), jam) is { } on) way = on.Trip;
                return new(way.Mode, way.Seconds * MinutesPerSecond, way.Money * MinutesPerSecond);
            }
            var trip = TripChooser.Choose(o.Rides, o.From, o.To, carFree, o.Drive * jam, TripChooser.ParkingSeconds, o.Walk, w.Prices);
            return new(trip.Mode, trip.Seconds * MinutesPerSecond, trip.Money * MinutesPerSecond);
        }

        public float ParkingMinutes => TripChooser.ParkingSeconds * MinutesPerSecond;

        public float MoneyFor(int resident, ShopMode by, float minutes)
        {
            int home = w.People.Home[resident], firm = w.People.Job[resident];
            var prices = w.Prices;
            if (by == ShopMode.Walk) return 0;
            if (by == ShopMode.ParkRide) return ParkRide(resident, w.People.Token(resident), home, firm, null, rode: true)?.Trip.Money * MinutesPerSecond ?? 0;
            if (by == ShopMode.Car)
            {
                var kept = w.HomeSpace(resident, home);
                Space? space = w.NeedsParking ? w.ExpectSpace(firm, w.People.Token(resident), home >= 0 ? w.CarDoors(kept?.Place ?? home) : Doors.Street(WayIn(firm).Gate), drove: true, w.Traffic.Paths) : null;
                var wheel = Math.Max(0, minutes / MinutesPerSecond - (space?.Walk ?? 0) - (kept?.Walk ?? 0));
                return prices.Drive(wheel, (space is { } s ? FeeFor(s, firm) : 0) + (kept is null ? 0 : Specs.ParkingFee / 2f)) * MinutesPerSecond;
            }
            var rides = home >= 0 ? Between(home, firm).Rides : WayIn(firm).Rides;
            return prices.Worth(by == ShopMode.Bus ? rides.BusFares : prices.BusToMetro(rides) ? rides.BothFares : rides.MetroFares) * MinutesPerSecond;
        }

        public float DriveMinutes(int home, int firm) => Between(home, firm).Drive * MinutesPerSecond;

        public IReadOnlyList<RideEnd> RidesFrom(int home)
        {
            if (_rides.TryGetValue(home, out var known)) return known;
            var ends = new List<RideEnd>();
            if (w.DoorsOf(home) is { Length: > 0 } doors) w.Transit.RidesFrom(doors, ends, atRush: true);
            return _rides[home] = ends;
        }

        /// <param name="home">The building they drive from: where they live, or the car park their car is kept at.</param>
        private float DriveTo(int home, in Space space) =>
            _drives.TryGetValue((home, space.Place), out var known) ? known : _drives[(home, space.Place)] = w.Traffic.Paths.Seconds(w.CarDoors(home), w.CarDoors(space.Place));

        private Ways Between(int home, int firm)
        {
            if (_ways.TryGetValue((home, firm), out var known)) return known;
            var (from, to) = (w.CellOf(home), w.CellOf(firm));
            if (from < 0 || to < 0) return _ways[(home, firm)] = new(from, to, float.PositiveInfinity, NoRides, float.PositiveInfinity);
            var (door, goal) = (w.DoorsOf(home), w.DoorsOf(firm));
            return _ways[(home, firm)] = new(from, to, w.Traffic.Paths.Seconds(w.CarsGetTo(home), Doors.ForCars(goal)), w.RideBetween(door, goal, atRush: true), w._onFootTo.AllTheWay(door, goal));
        }
    }
}
