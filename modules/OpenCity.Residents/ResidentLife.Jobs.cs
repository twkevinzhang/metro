namespace OpenCity.Sim;

/// <summary>People move in and find work.</summary>
public sealed partial class ResidentLife
{
    private readonly List<int> _vacant = [];
    /// <summary>By home, schooling and the schooling one's post asks for already: the best firm that had a place when somebody like that from there last looked.</summary>
    private readonly Dictionary<(int Home, Schooling Level, int Above), int> _nearest = [];
    /// <summary>The most schooling any firm in <see cref="_vacant"/> asks for.</summary>
    private Schooling _topNeed;
    /// <summary>What the newcomers so far are short of the next one who works, as a share.</summary>
    private double _workersDue;

    /// <summary>How many people from outside the city's firms can win over; the jobs beyond that are for residents.</summary>
    /// <param name="byMetro">Whether a metro line leads outside.</param>
    public static int OutsiderLimit(int jobs, bool byMetro) =>
        Math.Max(ResidentSpecs.OutsidersAlways, (int)(jobs * (byMetro ? ResidentSpecs.OutsiderShareByMetro : ResidentSpecs.OutsiderShare)));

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
                    people.LastDrive[r] = 0;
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
    /// Residents out of work take an open job they are schooled for: one that asks for the most there is, and the nearest of
    /// those. When the city has none left for them, they take one out of town.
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
        _nearest.Clear();
        var outsideJobsLeft = ResidentSpecs.OutsideJobs - workingOutside;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || !people.Worker[r] || people.Job[r] != Residents.None || people.Home[r] < 0) continue;
            var home = buildings.Lot(people.Home[r]);
            var network = components.Of(home.AccessCell);
            if (network < 0) continue;
            // places only fill up meanwhile, so what was nearest stays so until it is full
            var schooled = people.Schooled[r];
            var best = BestVacancy(home, network, schooled, above: -1);
            if (best >= 0)
            {
                people.Job[r] = best;
                staff[best]!.Occupants++;
                for (var level = (int)NeedOf(best); level < places.Length; level++) places[level]--;
                KeepOfficeHours(r, best);
                people.UnemployedDays[r] = 0;
            }
            else if (places[(int)schooled] <= 0 && linked.Contains(network) && outsideJobsLeft > 0)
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
    /// schooled for it. On one day in <see cref="ResidentSpecs.DaysBetweenLooks"/>, and after any long commute, they also look for a much nearer one that asks
    /// for no less, or, working out of town, for any in the city. Only from home: nobody walks out in the middle of the day.
    /// Goes by the open posts <see cref="FindWork"/> found.
    /// </summary>
    public void SwitchJobs(int day)
    {
        if (_vacant.Count == 0) return;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || !people.Worker[r] || people.Home[r] < 0 || people.Job[r] == Residents.None || people.State[r] != ResidentState.Home) continue;
            var now = people.Job[r] >= 0 ? NeedOf(people.Job[r]) : Schooling.None;
            var learnedMore = people.Schooled[r] > now && _topNeed > now;
            var looksNearer = people.LastCommute[r] > ResidentSpecs.LongCommute || r % ResidentSpecs.DaysBetweenLooks == day % ResidentSpecs.DaysBetweenLooks;
            if (!learnedMore && !looksNearer) continue;
            var home = buildings.Lot(people.Home[r]);
            var network = components.Of(home.AccessCell);
            if (network < 0) continue;
            var best = learnedMore ? BestVacancy(home, network, people.Schooled[r], above: (int)now) : -1;
            if (best < 0 && looksNearer)
            {
                best = BestVacancy(home, network, people.Schooled[r], above: (int)now - 1);
                if (best >= 0 && people.Job[r] >= 0 && !MuchNearer(home, best, people.Job[r])) continue;
            }
            if (best < 0) continue;
            if (people.Job[r] >= 0) staff[people.Job[r]]!.Occupants--;
            people.Job[r] = best;
            staff[best]!.Occupants++;
            KeepOfficeHours(r, best);
            people.FailDays[r] = 0;
            people.LastDrive[r] = 0;
            people.LastCommute[r] = 0;
        }
    }

    private bool MuchNearer(in Lot home, int firm, int than) =>
        buildings.Lot(firm).Cell.ManhattanTo(home.Cell) * ResidentSpecs.TimesNearerToMove <= buildings.Lot(than).Cell.ManhattanTo(home.Cell);

    private bool IsFull(int firm) => staff[firm]!.Occupants >= buildings.Capacity(firm);

    /// <summary>What <see cref="NearestVacancy"/> finds, remembered until that firm is full: places only fill up meanwhile.</summary>
    private int BestVacancy(in Lot home, int network, Schooling schooled, int above)
    {
        var key = (home.Id, schooled, above);
        if (!_nearest.TryGetValue(key, out var best) || best >= 0 && IsFull(best)) _nearest[key] = best = NearestVacancy(home, network, schooled, above);
        return best;
    }

    /// <summary>The firm on this road network with a place left that asks for the most schooling somebody has, and the nearest of those; or -1.</summary>
    /// <param name="above">Only firms that ask for more than this count.</param>
    private int NearestVacancy(in Lot home, int network, Schooling schooled, int above)
    {
        var best = -1;
        var bestDist = int.MaxValue;
        var bestNeed = Schooling.None;
        foreach (var id in _vacant)
        {
            var need = NeedOf(id);
            if (need > schooled || (int)need <= above || best >= 0 && need < bestNeed) continue;
            var firm = buildings.Lot(id);
            var dist = firm.Cell.ManhattanTo(home.Cell);
            if (best >= 0 && need == bestNeed && dist >= bestDist || IsFull(id) || components.Of(firm.AccessCell) != network) continue;
            (best, bestDist, bestNeed) = (id, dist, need);
        }
        return best;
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
        for (var room = (buildings.Capacity(id) - staff[id]!.Occupants) / ResidentSpecs.PlacesPerHire; room > 0 && budget > 0; room--, budget--, left--) Add(Residents.Outside, id);
    }
}
