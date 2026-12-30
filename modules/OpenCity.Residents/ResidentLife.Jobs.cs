namespace OpenCity.Sim;

/// <summary>People move in and find work.</summary>
public sealed partial class ResidentLife
{
    private readonly List<int> _vacant = [];
    /// <summary>By home, schooling and the schooling one's post asks for already: the firms somebody like that from there weighs up, as long as each has a place left.</summary>
    private readonly Dictionary<(int Home, Schooling Level, int Above), List<int>> _weighed = [];
    private readonly List<int> _fitting = [];
    /// <summary>Firms that somebody has asked the way to in this step.</summary>
    private readonly HashSet<int> _lookedUp = [];
    /// <summary>What the way to a firm was like for people from outside, and the game minute it was looked up.</summary>
    private readonly Dictionary<int, (long At, CommuteChoice? Way)> _waysIn = [];
    /// <summary>The most schooling any firm in <see cref="_vacant"/> asks for.</summary>
    private Schooling _topNeed;
    /// <summary>What the newcomers so far are short of the next one who works, as a share.</summary>
    private double _workersDue;

    /// <summary>How many people from outside the city's firms can win over; the jobs beyond that are for residents.</summary>
    /// <param name="wideOpen">Whether a metro line, or an elevated road off the highway, brings them into town.</param>
    public static int OutsiderLimit(int jobs, bool wideOpen) =>
        Math.Max(ResidentSpecs.OutsidersAlways, (int)(jobs * (wideOpen ? ResidentSpecs.OutsiderShareWideOpen : ResidentSpecs.OutsiderShare)));

    /// <summary>Whether firms look outside the city for staff at all: not while too many residents are out of work.</summary>
    public static bool HiresOutside(int unemployed, int population) => unemployed <= population / ResidentSpecs.ResidentsPerJobless;

    /// <summary>Homes with room left take people in, some of them commuters from outside who would rather live here: those with the worst way to work.</summary>
    /// <param name="demand">How much people want to live here; nobody comes unless it is above 0.</param>
    /// <param name="linked">Road networks that lead outside.</param>
    public void MoveIn(float demand, IReadOnlySet<int> linked)
    {
        if (demand <= 0) return;
        var from = new Dictionary<int, Stack<int>>();
        for (var id = 0; id < buildings.Count; id++)
        {
            if (!buildings.Exists(id) || buildings.Lot(id) is not { Zone: ZoneType.Residential } home || buildings.Abandoned(id) || !buildings.HasUtilities(id)) continue;
            var capacity = buildings.Capacity(id);
            var room = capacity - staff[id]!.Occupants;
            if (room <= 0) continue;
            var n = Math.Min(room, Math.Max(1, capacity / ResidentSpecs.StepsToFillAHome));
            var ways = NetworksOf(id).Where(linked.Contains).ToArray();
            for (var k = 0; k < n; k++)
            {
                // a job each time the shares of the newcomers add up to one more
                _workersDue += Shared.WorkerShare;
                var worker = _workersDue >= 1;
                if (worker) _workersDue--;
                if (worker && NextCommuter(from, ways) is var r and >= 0)
                {
                    people.Home[r] = id;
                    people.ForgetWay(r);
                    staff[id]!.Occupants++;
                }
                else Add(id, Residents.None, worker);
            }
        }
    }

    /// <summary>The next person who works on one of these road networks, the first that has any left, lives off the map and is at home just now, or -1: whoever has the worst way to work first.</summary>
    /// <param name="from">For each network, those who are left, the last of them next.</param>
    private int NextCommuter(Dictionary<int, Stack<int>> from, int[] networks)
    {
        foreach (var network in networks)
        {
            if (!from.TryGetValue(network, out var waiting)) from[network] = waiting = Commuters(network);
            while (waiting.TryPop(out var r))
                // somebody whose work is on two networks may have been taken from the other
                if (people.Home[r] == Residents.Outside) return r;
        }
        return -1;
    }

    private Stack<int> Commuters(int network)
    {
        var found = new List<(float Cost, int Who)>();
        for (var r = 0; r < people.Capacity; r++)
            if (people.Alive[r] && people.Home[r] == Residents.Outside && people.Job[r] >= 0 && people.State[r] == ResidentState.Home && NetworksOf(people.Job[r]).Contains(network))
            {
                var way = UsualWay(r);
                // those who drove are to be held against those who rode
                found.Add((way.Cost + (way.By is ShopMode.Car or ShopMode.ParkRide && people.LastCommute[r] > 0 ? commutes.ParkingMinutes : 0), r));
            }
        // of two alike, whoever came first
        found.Sort((a, b) => a.Cost != b.Cost ? a.Cost.CompareTo(b.Cost) : b.Who.CompareTo(a.Who));
        return new Stack<int>(found.Select(x => x.Who));
    }

    private Schooling NeedOf(int firm) => Shared.SchoolingNeeded(buildings.Lot(firm).Industry);

    /// <summary>
    /// Residents out of work take an open job they are schooled for: one that asks for the most there is, and of those the one
    /// that costs them least to get to, in time and money. When the city has none left for them, they take one out of town.
    /// </summary>
    /// <param name="workingOutside">Residents who had a job out of town at the last count.</param>
    /// <param name="linked">Road networks that lead outside.</param>
    public void FindWork(int workingOutside, IReadOnlySet<int> linked)
    {
        _vacant.Clear();
        for (var id = 0; id < buildings.Count; id++)
            if (buildings.Exists(id) && buildings.Lot(id) is { Kind: BuildingKind.Zoned, Zone: not ZoneType.Residential, AccessCell: >= 0 }
                && !buildings.Abandoned(id) && buildings.HasUtilities(id) && staff[id]!.Occupants < buildings.Capacity(id))
                _vacant.Add(id);

        // places open to somebody of each schooling
        Span<int> places = stackalloc int[4];
        _topNeed = Schooling.None;
        foreach (var id in _vacant)
        {
            var need = NeedOf(id);
            if (need > _topNeed) _topNeed = need;
            for (var level = (int)need; level < places.Length; level++) places[level] += buildings.Capacity(id) - staff[id]!.Occupants;
        }
        _weighed.Clear();
        _lookedUp.Clear();
        var outsideJobsLeft = ResidentSpecs.OutsideJobs - workingOutside;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || !people.Worker[r] || people.Job[r] != Residents.None || people.Home[r] < 0) continue;
            var home = buildings.Lot(people.Home[r]);
            if (home.AccessCell < 0) continue;
            var schooled = people.Schooled[r];
            var (best, _, by) = Best(r, home, above: -1, jam: 1);
            if (best >= 0)
            {
                people.Job[r] = best;
                staff[best]!.Occupants++;
                for (var level = (int)NeedOf(best); level < places.Length; level++) places[level]--;
                KeepOfficeHours(r, best);
                commutes.Took(r, best, by);
                people.UnemployedDays[r] = 0;
            }
            // where people need a space, there may be open jobs that nobody can get to
            else if ((places[(int)schooled] <= 0 || commutes.CountsSpaces) && components.AnyOf(home.Doors, linked) && outsideJobsLeft > 0)
            {
                outsideJobsLeft--;
                people.Job[r] = Residents.Outside;
                people.UnemployedDays[r] = 0;
            }
        }
    }

    /// <summary>
    /// How many firms that ask for this schooling could still win over: residents who work or would like to, are schooled
    /// enough, and hold no post that asks for as much.
    /// </summary>
    public int Hireable(Schooling need)
    {
        var n = 0;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || people.Home[r] < 0 || !people.Worker[r] || people.Schooled[r] < need) continue;
            if (people.Job[r] < 0 || Shared.SchoolingNeeded(buildings.Lot(people.Job[r]).Industry) < need) n++;
        }
        return n;
    }

    /// <summary>
    /// Whoever has learned more than their post asks for moves to an open one that asks for more, as long as they are
    /// schooled for it. Home from work on one day in <see cref="ResidentSpecs.DaysBetweenLooks"/>, and after any long commute, they also look
    /// for one that costs much less to get to and asks for no less, or, working out of town, for any in the city; but not
    /// those whom a train or bus got there in good time. Only from home: nobody walks out in the middle of the day.
    /// Goes by the open posts <see cref="FindWork"/> found.
    /// </summary>
    public void SwitchJobs()
    {
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || !people.Worker[r] || people.Home[r] < 0 || people.Job[r] == Residents.None || people.State[r] != ResidentState.Home) continue;
            if (_lookedUp.Count >= ResidentSpecs.FirmsLookedUpPerStep) return;
            var looks = people.LooksAround[r];
            people.LooksAround[r] = false;
            if (_vacant.Count == 0) continue;
            var job = people.Job[r];
            var now = job >= 0 ? NeedOf(job) : Schooling.None;
            var learnedMore = people.Schooled[r] > now && _topNeed > now;
            if (!learnedMore && !looks) continue;
            var home = buildings.Lot(people.Home[r]);
            if (home.AccessCell < 0) continue;
            var (best, _, by) = learnedMore ? Best(r, home, above: (int)now, JamOf(r)) : (-1, 0, default);
            if (best < 0 && looks)
            {
                var usual = UsualWay(r);
                if (usual is { By: ShopMode.Metro or ShopMode.Bus, Minutes: <= ResidentSpecs.ContentRide }) continue;
                (best, var cost, by) = Best(r, home, above: (int)now - 1, JamOf(r));
                if (job >= 0 && cost * ResidentSpecs.TimesQuickerToMove > usual.Cost) continue;
            }
            if (best < 0) continue;
            if (job >= 0) staff[job]!.Occupants--;
            people.Job[r] = best;
            staff[best]!.Occupants++;
            KeepOfficeHours(r, best);
            commutes.Took(r, best, by);
            people.FailDays[r] = 0;
            people.ForgetWay(r);
            people.LastCommute[r] = 0;
        }
    }

    /// <summary>How they got to work last time, or as far as nobody knows that any more, how they would.</summary>
    private CommuteChoice UsualWay(int r)
    {
        var known = people.LastCommute[r] > 0;
        if (known && (people.WorkRide[r] is not null || people.Job[r] < 0)) return Known(people.WorkRide[r] ?? ShopMode.Car);
        if (people.Job[r] < 0) return new(ShopMode.Car, float.PositiveInfinity);
        var way = people.Home[r] >= 0 ? WayTo(r, people.Job[r], 1) : FromOutside(people.Job[r]) ?? new(ShopMode.Car, float.PositiveInfinity);
        return known ? Known(way.By) : way;

        CommuteChoice Known(ShopMode by) => new(by, people.LastCommute[r], people.Job[r] < 0 ? 0 : commutes.MoneyFor(r, by, people.LastCommute[r]));
    }

    /// <summary>
    /// How many times as long as it looks now the last drive to work took. The roads are empty once everybody is home:
    /// without this any firm would seem near, and be no nearer in the morning.
    /// </summary>
    private float JamOf(int r)
    {
        if (people.Job[r] < 0 || people.WorkRide[r] is not (null or ShopMode.Car)) return 1;
        if (people.LastCommute[r] <= 0) return 1;
        _lookedUp.Add(people.Job[r]);
        var ratio = people.LastCommute[r] / commutes.DriveMinutes(people.Home[r], people.Job[r]);
        return ratio > 1 && float.IsFinite(ratio) ? ratio : 1;
    }

    private CommuteChoice WayTo(int r, int firm, float jam)
    {
        _lookedUp.Add(firm);
        return commutes.Choose(r, people.Home[r], firm, Residents.CarFree(r), jam);
    }

    private bool IsFull(int firm) => staff[firm]!.Occupants >= buildings.Capacity(firm);

    /// <summary>Of the firms somebody weighs up, the one that costs them least to get to in time and money, what that is in game minutes, and which way; or -1.</summary>
    private (int Firm, float Cost, ShopMode By) Best(int r, in Lot home, int above, float jam)
    {
        var (best, least, by) = (-1, float.PositiveInfinity, ShopMode.Car);
        foreach (var firm in Weighed(home, people.Schooled[r], above))
        {
            var way = WayTo(r, firm, jam);
            if (commutes.CountsSpaces && !float.IsFinite(way.Minutes)) continue;
            if (best < 0 || way.Cost < least) (best, least, by) = (firm, way.Cost, way.By);
        }
        return (best, least, by);
    }

    /// <summary>
    /// The firms worth weighing up for somebody who lives here: on a road network of theirs, with a place left, asking for the most
    /// schooling they have. The nearest, and the first that a train or bus gets them to: else nobody would hear of a firm down the line.
    /// </summary>
    /// <param name="above">Only firms that ask for more than this count.</param>
    private List<int> Weighed(in Lot home, Schooling schooled, int above)
    {
        var key = (home.Id, schooled, above);
        if (_weighed.TryGetValue(key, out var known) && !known.Exists(IsFull)) return known;
        var top = Schooling.None;
        _fitting.Clear();
        foreach (var id in _vacant)
        {
            var need = NeedOf(id);
            if (need > schooled || (int)need <= above || _fitting.Count > 0 && need < top || IsFull(id) || !components.Meet(home.Doors, buildings.Lot(id).Doors)) continue;
            if (need > top) _fitting.Clear();
            top = need;
            _fitting.Add(id);
        }
        var weighed = new List<int>();
        Span<int> dist = stackalloc int[ResidentSpecs.NearFirmsWeighed];
        foreach (var id in _fitting)
        {
            var d = buildings.Lot(id).Cell.ManhattanTo(home.Cell);
            // too far to walk and nowhere to park: such firms are not to crowd out the others
            if (commutes.CountsSpaces && d > ResidentSpecs.WalkCells && !commutes.MayDriveTo(id)) continue;
            var at = weighed.Count;
            while (at > 0 && dist[at - 1] > d) at--;
            if (at == dist.Length) continue;
            if (weighed.Count == dist.Length) weighed.RemoveAt(dist.Length - 1);
            dist[at..weighed.Count].CopyTo(dist[(at + 1)..]);
            dist[at] = d;
            weighed.Insert(at, id);
        }
        // with no more than that there are no others to hear of
        if (_fitting.Count > weighed.Count) AddDownTheLine(home, weighed);
        return _weighed[key] = weighed;
    }

    private void AddDownTheLine(in Lot home, List<int> weighed)
    {
        var most = weighed.Count + ResidentSpecs.RideFirmsWeighed;
        foreach (var end in commutes.RidesFrom(home.Id))
        foreach (var id in _fitting)
        {
            if (Array.TrueForAll(buildings.Lot(id).Doors, d => Grid.FromIndex(d.Cell).ManhattanTo(end.Cell) > end.Reach) || weighed.Contains(id)) continue;
            weighed.Add(id);
            if (weighed.Count == most) return;
        }
    }

    /// <summary>
    /// Commuters from outside fill what <see cref="FindWork"/> has just left open where no schooling is asked for: like anybody
    /// else they would rather have the post that costs them least to get to, in time and money.
    /// </summary>
    /// <param name="left">How many more may come.</param>
    /// <param name="linked">Road networks that lead outside. Elsewhere only a train brings them.</param>
    public void HireOutsiders(int left, IReadOnlySet<int> linked)
    {
        var budget = Math.Min(ResidentSpecs.HiresPerStep, left);
        if (budget <= 0) return;
        LookUpWaysIn();
        var open = new List<(float Cost, int Firm)>();
        foreach (var id in _vacant)
            if (NeedOf(id) == Schooling.None && _waysIn.TryGetValue(id, out var known) && known.Way is { } way && (way.By is ShopMode.Metro or ShopMode.ParkRide || components.AnyOf(buildings.Lot(id).Doors, linked)))
                open.Add((way.Cost, id));
        open.Sort();
        foreach (var (_, id) in open)
            for (var room = (buildings.Capacity(id) - staff[id]!.Occupants + ResidentSpecs.PlacesPerHire - 1) / ResidentSpecs.PlacesPerHire; room > 0; room--)
            {
                // the last space may just have gone
                if (commutes.ComesFromOutside(id) is not { } way) break;
                commutes.Took(Add(Residents.Outside, id), id, way.By);
                if (--budget == 0) return;
            }
    }

    /// <summary>Finds out about the firms nothing is known of yet, then those that were looked up longest ago. One that nobody could get to is asked about again at once: a road or a car park may have come.</summary>
    private void LookUpWaysIn()
    {
        var now = clock.Tick / SimClock.TicksPerGameMinute;
        foreach (var gone in _waysIn.Keys.Where(id => !buildings.Exists(id)).ToList()) _waysIn.Remove(gone);
        var due = _vacant.Where(id => NeedOf(id) == Schooling.None)
            .Select(id => _waysIn.TryGetValue(id, out var known) ? (known.At, Firm: id, Due: known.Way is null || now - known.At >= ResidentSpecs.OutsideWayMinutes) : (At: long.MinValue, Firm: id, Due: true))
            .Where(x => x.Due).Order().Take(ResidentSpecs.OutsideWaysPerStep).ToList();
        foreach (var (_, id, _) in due) _waysIn[id] = (now, commutes.ComesFromOutside(id));
    }

    private CommuteChoice? FromOutside(int firm) => _waysIn.TryGetValue(firm, out var known) ? known.Way : null;
}
