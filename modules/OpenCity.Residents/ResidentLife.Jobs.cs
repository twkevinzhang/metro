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

    /// <summary>Homes with room left take people in, some of them commuters from outside who would rather live here.</summary>
    /// <param name="demand">How much people want to live here; nobody comes unless it is above 0.</param>
    /// <param name="linked">Road networks that lead outside.</param>
    public void MoveIn(float demand, IReadOnlySet<int> linked)
    {
        if (demand <= 0) return;
        // how far the search for commuters has come, for each road network
        var from = new Dictionary<int, int>();
        for (var id = 0; id < buildings.Count; id++)
        {
            if (!buildings.Exists(id) || buildings.Lot(id) is not { Zone: ZoneType.Residential } home || buildings.Abandoned(id) || !buildings.HasUtilities(id)) continue;
            var capacity = buildings.Capacity(id);
            var room = capacity - staff[id]!.Occupants;
            if (room <= 0) continue;
            var n = Math.Min(room, Math.Max(1, capacity / ResidentSpecs.StepsToFillAHome));
            var network = components.Of(home.AccessCell);
            var leadsOut = linked.Contains(network);
            for (var k = 0; k < n; k++)
            {
                // a job each time the shares of the newcomers add up to one more
                _workersDue += Shared.WorkerShare;
                var worker = _workersDue >= 1;
                if (worker) _workersDue--;
                if (worker && leadsOut && NextCommuter(from, network) is var r and >= 0)
                {
                    people.Home[r] = id;
                    people.ForgetWay(r);
                    staff[id]!.Occupants++;
                }
                else Add(id, Residents.None, worker);
            }
        }
    }

    /// <summary>The next person who works on this road network, lives off the map and is at home just now, or -1.</summary>
    private int NextCommuter(Dictionary<int, int> from, int network)
    {
        for (var r = from.GetValueOrDefault(network); r < people.Capacity; r++)
        {
            if (!people.Alive[r] || people.Home[r] != Residents.Outside || people.Job[r] < 0 || people.State[r] != ResidentState.Home) continue;
            if (NetworkOf(people.Job[r]) != network) continue;
            from[network] = r + 1;
            return r;
        }
        from[network] = people.Capacity;
        return -1;
    }

    private Schooling NeedOf(int firm) => Shared.SchoolingNeeded(buildings.Lot(firm).Industry);

    /// <summary>
    /// Residents out of work take an open job they are schooled for: one that asks for the most there is, and of those the one
    /// they would get to soonest. When the city has none left for them, they take one out of town.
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
            var network = components.Of(home.AccessCell);
            if (network < 0) continue;
            var schooled = people.Schooled[r];
            var (best, _, by) = Quickest(r, home, network, above: -1, jam: 1);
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
            else if ((places[(int)schooled] <= 0 || commutes.CountsSpaces) && linked.Contains(network) && outsideJobsLeft > 0)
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
    /// for one that is much quicker to get to and asks for no less, or, working out of town, for any in the city; but not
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
            var network = components.Of(home.AccessCell);
            if (network < 0) continue;
            var (best, _, by) = learnedMore ? Quickest(r, home, network, above: (int)now, JamOf(r)) : (-1, 0, default);
            if (best < 0 && looks)
            {
                var usual = UsualWay(r);
                if (usual is { By: ShopMode.Metro or ShopMode.Bus, Minutes: <= ResidentSpecs.ContentRide }) continue;
                (best, var minutes, by) = Quickest(r, home, network, above: (int)now - 1, JamOf(r));
                if (job >= 0 && minutes * ResidentSpecs.TimesQuickerToMove > usual.Minutes) continue;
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
        if (known && (people.WorkRide[r] is not null || people.Job[r] < 0)) return new(people.WorkRide[r] ?? ShopMode.Car, people.LastCommute[r]);
        if (people.Job[r] < 0) return new(ShopMode.Car, float.PositiveInfinity);
        var way = WayTo(r, people.Job[r], 1);
        return known ? way with { Minutes = people.LastCommute[r] } : way;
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

    /// <summary>Of the firms somebody weighs up, the one they would get to soonest, in how many game minutes and which way; or -1.</summary>
    private (int Firm, float Minutes, ShopMode By) Quickest(int r, in Lot home, int network, int above, float jam)
    {
        var (best, soonest, by) = (-1, float.PositiveInfinity, ShopMode.Car);
        foreach (var firm in Weighed(home, network, people.Schooled[r], above))
        {
            var way = WayTo(r, firm, jam);
            if (commutes.CountsSpaces && !float.IsFinite(way.Minutes)) continue;
            if (best < 0 || way.Minutes < soonest) (best, soonest, by) = (firm, way.Minutes, way.By);
        }
        return (best, soonest, by);
    }

    /// <summary>
    /// The firms worth weighing up for somebody who lives here: on this road network, with a place left, asking for the most
    /// schooling they have. The nearest, and the first that a train or bus gets them to: else nobody would hear of a firm down the line.
    /// </summary>
    /// <param name="above">Only firms that ask for more than this count.</param>
    private List<int> Weighed(in Lot home, int network, Schooling schooled, int above)
    {
        var key = (home.Id, schooled, above);
        if (_weighed.TryGetValue(key, out var known) && !known.Exists(IsFull)) return known;
        var top = Schooling.None;
        _fitting.Clear();
        foreach (var id in _vacant)
        {
            var need = NeedOf(id);
            if (need > schooled || (int)need <= above || _fitting.Count > 0 && need < top || IsFull(id) || NetworkOf(id) != network) continue;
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
            if (Grid.FromIndex(buildings.Lot(id).AccessCell).ManhattanTo(end.Cell) > end.Reach || weighed.Contains(id)) continue;
            weighed.Add(id);
            if (weighed.Count == most) return;
        }
    }

    /// <summary>Commuters from outside fill what <see cref="FindWork"/> has just left open where no schooling is asked for: by road first, then along each metro line that leads out.</summary>
    /// <param name="left">How many more may come.</param>
    /// <param name="linked">Road networks that lead outside.</param>
    /// <param name="lines">For each metro line from outside, where the stations stand that it brings people to, changes included.</param>
    /// <param name="walkCells">How far people walk from a station.</param>
    public void HireOutsiders(int left, IReadOnlySet<int> linked, IReadOnlyList<Int2[]> lines, int walkCells)
    {
        var budget = Math.Min(ResidentSpecs.HiresPerStep, left);
        foreach (var id in _vacant)
        {
            if (NeedOf(id) != Schooling.None || !linked.Contains(NetworkOf(id))) continue;
            Hire(id, ref budget, ref left);
            if (budget <= 0) break;
        }
        foreach (var reached in lines)
        {
            budget = Math.Min(ResidentSpecs.HiresPerOutsideLine, left);
            foreach (var id in _vacant)
            {
                if (budget <= 0) break;
                if (NeedOf(id) != Schooling.None) continue;
                var door = Grid.FromIndex(buildings.Lot(id).AccessCell);
                if (Array.Exists(reached, s => s.ManhattanTo(door) <= walkCells)) Hire(id, ref budget, ref left);
            }
        }
    }

    private void Hire(int id, ref int budget, ref int left)
    {
        for (var room = (buildings.Capacity(id) - staff[id]!.Occupants) / ResidentSpecs.PlacesPerHire; room > 0 && budget > 0; room--, budget--, left--)
        {
            if (commutes.ComesFromOutside(id) is not { } by) return;
            commutes.Took(Add(Residents.Outside, id), id, by);
        }
    }
}
