using System.Diagnostics;

namespace OpenCity.Sim;

/// <summary>
/// Keeps the last days of buildings that people want to leave, so that the player can see afterwards what drove them out.
/// Nothing in the city goes by any of this.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>For so long at a time the ways of the night's days are laid, at least one map each city step. One alone can take longer than this.</summary>
    private const double LayMilliseconds = 8;

    internal TripLog Trips { get; } = new();
    internal JamLog Jams { get; } = new();

    private readonly WayMap _pastWays = new();
    private Pathfinder? _pastDrives;
    /// <summary>The traffic of the hour whose trips are being laid, link by link.</summary>
    private readonly float[] _jamThen = new float[RoadNetwork.LinkCount];
    /// <summary>The days kept tonight, before their trips are known.</summary>
    private readonly List<(Building Of, PastDay Day)> _keptTonight = [];
    private readonly Queue<(Building Of, PastDay Day, TripView View)> _toLay = [];

    /// <summary>What there is to see on the map of a building.</summary>
    public static TripView[] ViewsOf(Building b) =>
        b.Kind != BuildingKind.Zoned ? []
        : b.IsMall ? [TripView.Commute, TripView.Freight, TripView.Customers]
        : IndustrySpecs.RunsLorries(b.Industry) ? [TripView.Commute, TripView.Freight]
        : [TripView.Commute];

    /// <summary>The view that shows why a building was given up.</summary>
    public static TripView ViewFor(ExitReason why) =>
        why switch { ExitReason.Freight => TripView.Freight, ExitReason.Customers => TripView.Customers, _ => TripView.Commute };

    /// <summary>The bad days a building had in a row, the oldest first.</summary>
    public IReadOnlyList<PastDay> PastDaysOf(Building b)
    {
        foreach (var d in b.Past)
            foreach (var view in ViewsOf(b)) Lay(b, d, view);
        return b.Past;
    }

    /// <summary>The trips of the last 24 full hours to and from a building in use, with the ways of one view.</summary>
    public BuildingTrips LastTripsOf(Building b, TripView view)
    {
        var (today, yesterday) = (new TripSet(Jams.Today), new TripSet(Jams.Yesterday));
        today.Hauls.AddRange(Trips.Hauls.Where(t => t.Hour < Trips.Hour && Concerns(t, b)));
        yesterday.Hauls.AddRange(Trips.HaulsYesterday.Where(t => t.Hour >= Trips.Hour && Concerns(t, b)));
        today.Visits.AddRange(Trips.Visits.Where(t => t.Hour < Trips.Hour && t.Mall == b.Id));
        yesterday.Visits.AddRange(Trips.VisitsYesterday.Where(t => t.Hour >= Trips.Hour && t.Mall == b.Id));
        var trips = new BuildingTrips();
        Count(trips, yesterday, today);
        trips.Laid[(int)view] = LayView(b, view, yesterday, today);
        return trips;
    }

    /// <summary>A mall goes by what it gets, a firm by what it sends out.</summary>
    private static bool Concerns(in Haul t, Building b) => (b.IsMall ? t.To : t.From) == b.Id;

    // ---- midnight ----

    /// <summary>The day that ends now goes on a building's record, once at most. Its books must not have started afresh yet.</summary>
    private void KeepDay(Building b, ExitReason why)
    {
        // the clock says tomorrow already
        var day = Clock.Day - 1;
        if (b.Past is [.., var last] && last.Day == day) return;
        var past = new PastDay
        {
            Day = day, Why = why, Powered = b.Powered, Watered = b.Watered, Due = b.Zone == ZoneType.Residential ? 0 : b.DueToday,
            Attendance = b.Attendance, Commute = b.CommuteYesterday, FreightRatio = b.FreightRatio, Stranded = b.LastDay.Stranded,
            Needed = b.IsMall ? CommerceSpecs.CustomersNeeded(b.Level) : 0,
        };
        past.Trips.Arrived = b.Zone == ZoneType.Residential ? 0 : b.ArrivalsToday;
        b.Past.Add(past);
        if (b.Past.Count > MoveOut.Days) b.Past.RemoveAt(0);
        _keptTonight.Add((b, past));
    }

    /// <summary>Hands the days kept tonight their trips, before the log starts a new day.</summary>
    private void CollectTrips()
    {
        if (_keptTonight.Count == 0) return;
        var sets = new Dictionary<int, TripSet>();
        foreach (var (b, _) in _keptTonight) sets[b.Id] = new(Jams.Today);
        foreach (var t in Trips.Work)
        {
            if (sets.TryGetValue(t.Home, out var home)) home.Work.Add(t);
            if (sets.TryGetValue(t.Job, out var job)) job.Work.Add(t);
        }
        foreach (var t in Trips.Hauls)
        {
            if (sets.TryGetValue(t.From, out var from) && Concerns(t, Buildings[t.From]!)) from.Hauls.Add(t);
            if (sets.TryGetValue(t.To, out var to) && Concerns(t, Buildings[t.To]!)) to.Hauls.Add(t);
        }
        foreach (var t in Trips.Visits)
            if (sets.TryGetValue(t.Mall, out var mall)) mall.Visits.Add(t);
        foreach (var (b, day) in _keptTonight)
        {
            day.Pending = sets[b.Id];
            var arrived = day.Trips.Arrived;
            Count(day.Trips, day.Pending);
            if (b.Zone == ZoneType.Residential) day.Due = day.Pending.Work.Count;
            else day.Trips.Arrived = arrived;
            foreach (var view in ViewsOf(b)) _toLay.Enqueue((b, day, view));
        }
        _keptTonight.Clear();
    }

    private static void Count(BuildingTrips into, params ReadOnlySpan<TripSet> sets)
    {
        var (free, took) = (0f, 0f);
        foreach (var set in sets)
        {
            foreach (var t in set.Work)
                if (t.Bad) into.Late++;
                else into.Arrived++;
            foreach (var t in set.Hauls)
            {
                if (t.Failed) into.Undelivered++;
                else into.Delivered++;
                free += t.Free;
                took += t.Took;
            }
            foreach (var t in set.Visits)
            {
                if (t.End == VisitEnd.Served) into.Served++;
                else if (t.End == VisitEnd.Empty) into.LeftEmpty++;
                else into.Missed++;
                if (t.Home == Residents.Outside) into.Outside++;
            }
        }
        into.HaulRatio = free > 0 ? took / free : 0;
    }

    // ---- the ways ----

    /// <summary>Lays the ways of some of the days that wait for it.</summary>
    private void LaySome()
    {
        if (_toLay.Count == 0) return;
        var since = Stopwatch.GetTimestamp();
        do
        {
            LayNext();
        }
        while (_toLay.Count > 0 && Stopwatch.GetElapsedTime(since).TotalMilliseconds < LayMilliseconds);
    }

    /// <summary>Lays the ways of every day that still waits for it, for a save.</summary>
    internal void LayAll()
    {
        while (_toLay.Count > 0) LayNext();
    }

    /// <summary>Leaves out what has been pulled down or forgotten since.</summary>
    private void LayNext()
    {
        var (b, day, view) = _toLay.Dequeue();
        if (Buildings[b.Id] == b && b.Past.Contains(day)) Lay(b, day, view);
    }

    private void Lay(Building b, PastDay day, TripView view)
    {
        if (day.Pending is not { } trips || day.Trips.Laid[(int)view] != TripWays.None) return;
        day.Trips.Laid[(int)view] = LayView(b, view, trips);
        if (ViewsOf(b).All(v => day.Trips.Laid[(int)v] != TripWays.None)) day.Pending = null;
    }

    private void ForgetTrips(int id)
    {
        Trips.Forget(id);
        foreach (var (_, day, _) in _toLay) day.Pending?.Forget(id);
    }

    private TripWays LayView(Building b, TripView view, params TripSet[] sets)
    {
        _pastDrives ??= new Pathfinder(Roads, link => Roads.SpeedLimit(link) * (1 - _jamThen[link])) { OneCostPerEpoch = true };
        var (ends, by) = (new HashSet<int>(), new int[4]);
        Transit.Buses.Aside(() =>
        {
            _pastWays.Begin(this, _pastDrives);
            foreach (var set in sets)
                switch (view)
                {
                    case TripView.Commute:
                        foreach (var hour in set.Work.GroupBy(t => t.Hour))
                        {
                            Meet(set.Jams, hour.Key);
                            foreach (var t in hour) Person(t.Resident, t.Home, t.Job, t.Way, commute: true, other: t.Job == b.Id ? t.Home : t.Job);
                        }
                        break;
                    case TripView.Freight:
                        foreach (var hour in set.Hauls.GroupBy(t => t.Hour))
                        {
                            Meet(set.Jams, hour.Key);
                            foreach (var t in hour)
                            {
                                End(t.From == b.Id ? t.To : t.From);
                                if (!float.IsFinite(_pastDrives.TravelSeconds(t.FromCell, t.ToCell))) continue;
                                _pastWays.Drive(t.FromCell, t.ToCell);
                                by[(int)ShopMode.Car]++;
                            }
                        }
                        break;
                    default:
                        foreach (var hour in set.Visits.GroupBy(t => t.Hour))
                        {
                            Meet(set.Jams, hour.Key);
                            foreach (var t in hour) Person(t.Resident, t.Home, t.Mall, t.Way, commute: false, other: t.Home);
                        }
                        break;
                }
            _pastWays.Finish();
        });
        return new(Strokes.Join(_pastWays.Stretches), [.. ends], by);

        void Meet(JamDay day, int hour)
        {
            // what has been added so far goes by the traffic it met
            _pastWays.Meet(link => _jamThen[link]);
            var (links, jams) = day.At[hour];
            Array.Clear(_jamThen);
            for (var i = 0; i < links.Length; i++) _jamThen[links[i]] = jams[i] / 255f;
            _pastDrives.Epoch++;
        }

        void Person(int who, int from, int to, ShopMode way, bool commute, int other)
        {
            End(other);
            if (from == TripLog.Gone || to == TripLog.Gone) return;
            if (_pastWays.Add(new SetsOut(who, 0, from, to, KindCar, commute, CarFree: false, RememberedDrive: 0), way) is { } mode) by[(int)mode]++;
        }

        void End(int building)
        {
            if (building >= 0 && Buildings[building] is { } at) ends.Add(Grid.Index(at.Cell));
        }
    }

    private void OnHaulEnded(HaulEnded h) => Trips.Add(h with { From = Still(h.From, h.FromCell), To = Still(h.To, h.ToCell) });

    /// <summary>The number of a building, unless something else goes by it since the lorry set out.</summary>
    private int Still(int id, int door) => id < 0 || Buildings.ElementAtOrDefault(id)?.AccessCell == door ? id : TripLog.Gone;

    private void NoteVisit(int resident, int mall, ShopMode by, VisitEnd end)
    {
        if (mall >= 0) Trips.Visited(resident, People.Home[resident], mall, by, end);
    }
}
