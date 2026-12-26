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

        public void Forget()
        {
            _ways.Clear();
            _rides.Clear();
        }

        public CommuteChoice Choose(int home, int firm, bool carFree, float jam)
        {
            var o = Between(home, firm);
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
