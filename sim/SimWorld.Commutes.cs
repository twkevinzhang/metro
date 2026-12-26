namespace OpenCity.Sim;

public sealed partial class SimWorld
{
    private Commutes _commutes = null!;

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

        public void Forget()
        {
            _ways.Clear();
            _rides.Clear();
            _drives.Clear();
        }

        public bool CountsSpaces => w.NeedsParking;

        public bool MayDriveTo(int firm) => w._parks.Expects(firm, staff: true) || w.CarParksNear(firm).Any(s => w._parks.Expects(s.Place, staff: true));

        public void Took(int resident, int firm, ShopMode by)
        {
            if (!w.NeedsParking) return;
            var token = w.People.Token(resident);
            w._parks.Fulfil(token);
            var home = w.People.Home[resident];
            var from = home >= 0 ? w.CellOf(home) : w.GateFor(w.CellOf(firm), token, inbound: true);
            if (by == ShopMode.Car && w.ExpectSpace(firm, token, from, drove: false, w.Traffic.Paths) is { } space) w._parks.Promise(space.Place, token);
        }

        public ShopMode? ComesFromOutside(int firm)
        {
            if (!w.NeedsParking || MayDriveTo(firm) && w.GateFor(w.CellOf(firm), firm, inbound: true) >= 0) return ShopMode.Car;
            var rides = w.RideBetween(OffMap, w.Door(firm, w.CellOf(firm)));
            return float.IsFinite(Math.Min(rides.Metro, rides.Both)) ? ShopMode.Metro : float.IsFinite(rides.Bus) ? ShopMode.Bus : null;
        }

        /// <summary>Whether somebody drives to a firm as it is, as far as is known.</summary>
        private bool DrivesTo(int resident, int firm) =>
            w.People.Job[resident] == firm && (w.People.WorkRide[resident] is ShopMode.Car || w.People.WorkRide[resident] is null && w.People.LastDrive[resident] > 0);

        public CommuteChoice Choose(int resident, int home, int firm, bool carFree, float jam)
        {
            var o = Between(home, firm);
            if (w.NeedsParking)
            {
                var drive = float.PositiveInfinity;
                if (w.ExpectSpace(firm, w.People.Token(resident), o.From, DrivesTo(resident, firm), w.Traffic.Paths) is { } space)
                    drive = (space.Place == firm ? o.Drive : DriveTo(home, o.From, space)) * jam + space.Walk;
                var way = TripChooser.Choose(o.Rides, o.From, o.To, false, drive, TripChooser.ParkingSeconds, o.Walk);
                return new(way.Mode, way.Seconds * MinutesPerSecond);
            }
            var trip = TripChooser.Choose(o.Rides, o.From, o.To, carFree, o.Drive * jam, TripChooser.ParkingSeconds, o.Walk);
            return new(trip.Mode, trip.Seconds * MinutesPerSecond);
        }

        public float DriveMinutes(int home, int firm) => Between(home, firm).Drive * MinutesPerSecond;

        public IReadOnlyList<RideEnd> RidesFrom(int home)
        {
            if (_rides.TryGetValue(home, out var known)) return known;
            var ends = new List<RideEnd>();
            if (w.CellOf(home) is >= 0 and var cell) w.Transit.RidesFrom(w.Door(home, cell), ends);
            return _rides[home] = ends;
        }

        private float DriveTo(int home, int from, in Space space) =>
            _drives.TryGetValue((home, space.Place), out var known) ? known : _drives[(home, space.Place)] = w.Traffic.Paths.TravelSeconds(from, space.Cell);

        private Ways Between(int home, int firm)
        {
            if (_ways.TryGetValue((home, firm), out var known)) return known;
            var (from, to) = (w.CellOf(home), w.CellOf(firm));
            if (from < 0 || to < 0) return _ways[(home, firm)] = new(from, to, float.PositiveInfinity, new(float.PositiveInfinity, default, float.PositiveInfinity, default, float.PositiveInfinity, default), float.PositiveInfinity);
            var (door, goal) = (w.Door(home, from), w.Door(firm, to));
            return _ways[(home, firm)] = new(from, to, w.Traffic.Paths.TravelSeconds(from, to), w.RideBetween(door, goal), w._onFootTo.AllTheWay(door, goal));
        }
    }
}
