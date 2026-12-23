namespace OpenCity.Sim;

/// <summary>People move in and find work.</summary>
public sealed partial class ResidentLife
{
    private readonly List<int> _vacant = [];
    /// <summary>By home: the nearest firm that had a place when somebody from there last looked.</summary>
    private readonly Dictionary<int, int> _nearest = [];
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

    /// <summary>Residents out of work take the nearest open job there is, or one out of town when the city has none left.</summary>
    /// <param name="workingOutside">Residents who had a job out of town at the last count.</param>
    /// <param name="linked">Road networks that lead outside.</param>
    public void FindWork(int workingOutside, IReadOnlySet<int> linked)
    {
        _vacant.Clear();
        for (var id = 0; id < buildings.Count; id++)
            if (buildings.Exists(id) && buildings.Lot(id) is { Kind: BuildingKind.Zoned, Zone: not ZoneType.Residential, AccessCell: >= 0 }
                && !buildings.Abandoned(id) && buildings.HasUtilities(id) && staff[id]!.Occupants < buildings.Capacity(id))
                _vacant.Add(id);

        var places = _vacant.Sum(id => buildings.Capacity(id) - staff[id]!.Occupants);
        _nearest.Clear();
        var outsideJobsLeft = ResidentSpecs.OutsideJobs - workingOutside;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || !people.Worker[r] || people.Job[r] != Residents.None || people.Home[r] < 0) continue;
            var home = buildings.Lot(people.Home[r]);
            var network = components.Of(home.AccessCell);
            if (network < 0) continue;
            // places only fill up meanwhile, so what was nearest stays so until it is full
            if (!_nearest.TryGetValue(home.Id, out var best) || best >= 0 && IsFull(best)) _nearest[home.Id] = best = NearestVacancy(home, network);
            if (best >= 0)
            {
                people.Job[r] = best;
                staff[best]!.Occupants++;
                places--;
                KeepOfficeHours(r, best);
                people.UnemployedDays[r] = 0;
            }
            else if (places <= 0 && linked.Contains(network) && outsideJobsLeft > 0)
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

    private bool IsFull(int firm) => staff[firm]!.Occupants >= buildings.Capacity(firm);

    /// <summary>The nearest firm with a place left on this road network, or -1.</summary>
    private int NearestVacancy(in Lot home, int network)
    {
        var best = -1;
        var bestDist = int.MaxValue;
        foreach (var id in _vacant)
        {
            var firm = buildings.Lot(id);
            var dist = firm.Cell.ManhattanTo(home.Cell);
            if (dist >= bestDist || IsFull(id) || components.Of(firm.AccessCell) != network) continue;
            (best, bestDist) = (id, dist);
        }
        return best;
    }

    /// <summary>Commuters from outside fill what <see cref="FindWork"/> has just left open: by road first, then along each metro line that leads out.</summary>
    /// <param name="left">How many more may come.</param>
    /// <param name="linked">Road networks that lead outside.</param>
    /// <param name="lines">For each metro line from outside, where the stations stand that it brings people to, changes included.</param>
    /// <param name="walkCells">How far people walk from a station.</param>
    public void HireOutsiders(int left, IReadOnlySet<int> linked, IReadOnlyList<Int2[]> lines, int walkCells)
    {
        var budget = Math.Min(ResidentSpecs.HiresPerStep, left);
        foreach (var id in _vacant)
        {
            if (!linked.Contains(NetworkOf(id))) continue;
            Hire(id, ref budget, ref left);
            if (budget <= 0) break;
        }
        foreach (var reached in lines)
        {
            budget = Math.Min(ResidentSpecs.HiresPerOutsideLine, left);
            foreach (var id in _vacant)
            {
                if (budget <= 0) break;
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
