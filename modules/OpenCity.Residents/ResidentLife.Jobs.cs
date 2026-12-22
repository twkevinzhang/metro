namespace OpenCity.Sim;

/// <summary>People move in and find work.</summary>
public sealed partial class ResidentLife
{
    private readonly List<int> _vacant = [];

    /// <summary>How many people from outside the city's firms can win over; the jobs beyond that are for residents.</summary>
    /// <param name="byMetro">Whether a metro line leads outside.</param>
    public static int OutsiderLimit(int jobs, bool byMetro) =>
        Math.Max(ResidentSpecs.OutsidersAlways, (int)(jobs * (byMetro ? ResidentSpecs.OutsiderShareByMetro : ResidentSpecs.OutsiderShare)));

    /// <summary>Whether firms look outside the city for staff at all: not while too many residents are out of work.</summary>
    public static bool HiresOutside(int unemployed, int population) => unemployed <= population / ResidentSpecs.ResidentsPerJobless;

    /// <summary>Homes with room left take people in, some of them commuters from outside who would rather live here.</summary>
    /// <param name="demand">How much people want to live here; nobody comes unless it is above 0.</param>
    /// <param name="pace">How many times as fast as pace 1 the city grows.</param>
    /// <param name="linked">Road networks that lead outside.</param>
    public void MoveIn(float demand, int pace, IReadOnlySet<int> linked)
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
            var n = Math.Min(room, Math.Max(1, capacity * pace / ResidentSpecs.StepsToFillAHome));
            var network = components.Of(home.AccessCell);
            var leadsOut = linked.Contains(network);
            for (var k = 0; k < n; k++)
            {
                var worker = rng.NextDouble() < ResidentSpecs.WorkerShare;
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

    /// <summary>Residents out of work take the nearest open job among a few they look at, or else, now and then, one out of town.</summary>
    /// <param name="workingOutside">Residents who had a job out of town at the last count.</param>
    /// <param name="linked">Road networks that lead outside.</param>
    public void FindWork(int workingOutside, IReadOnlySet<int> linked)
    {
        _vacant.Clear();
        for (var id = 0; id < buildings.Count; id++)
            if (buildings.Exists(id) && buildings.Lot(id) is { Kind: BuildingKind.Zoned, Zone: not ZoneType.Residential, AccessCell: >= 0 }
                && !buildings.Abandoned(id) && buildings.HasUtilities(id) && staff[id]!.Occupants < buildings.Capacity(id))
                _vacant.Add(id);

        var outsideJobsLeft = ResidentSpecs.OutsideJobs - workingOutside;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r] || !people.Worker[r] || people.Job[r] != Residents.None || people.Home[r] < 0) continue;
            var home = buildings.Lot(people.Home[r]);
            var network = components.Of(home.AccessCell);
            if (network < 0) continue;
            var best = -1;
            var bestDist = int.MaxValue;
            for (var k = 0; k < ResidentSpecs.FirmsLookedAt && _vacant.Count > 0; k++)
            {
                var idx = rng.Next(_vacant.Count);
                var id = _vacant[idx];
                if (staff[id]!.Occupants >= buildings.Capacity(id))
                {
                    _vacant[idx] = _vacant[^1];
                    _vacant.RemoveAt(_vacant.Count - 1);
                    continue;
                }
                var firm = buildings.Lot(id);
                if (components.Of(firm.AccessCell) != network) continue;
                var dist = firm.Cell.ManhattanTo(home.Cell);
                if (dist < bestDist) { bestDist = dist; best = id; }
            }
            if (best >= 0)
            {
                people.Job[r] = best;
                staff[best]!.Occupants++;
                KeepOfficeHours(r, best);
                people.UnemployedDays[r] = 0;
            }
            else if (_vacant.Count == 0 && linked.Contains(network) && outsideJobsLeft > 0 && rng.NextDouble() < ResidentSpecs.OutsideJobChance)
            {
                outsideJobsLeft--;
                people.Job[r] = Residents.Outside;
                people.UnemployedDays[r] = 0;
            }
        }
    }

    /// <summary>Commuters from outside fill what <see cref="FindWork"/> has just left open: by road first, then along each metro line that leads out.</summary>
    /// <param name="left">How many more may come.</param>
    /// <param name="pace">How many times as fast as pace 1 the city grows.</param>
    /// <param name="linked">Road networks that lead outside.</param>
    /// <param name="lines">For each metro line from outside, where the stations stand that it brings people to, changes included.</param>
    /// <param name="walkCells">How far people walk from a station.</param>
    public void HireOutsiders(int left, int pace, IReadOnlySet<int> linked, IReadOnlyList<Int2[]> lines, int walkCells)
    {
        var budget = Math.Min(ResidentSpecs.HiresPerStep * pace, left);
        foreach (var id in _vacant)
        {
            if (!linked.Contains(NetworkOf(id))) continue;
            Hire(id, ref budget, ref left);
            if (budget <= 0) break;
        }
        foreach (var reached in lines)
        {
            budget = Math.Min(ResidentSpecs.HiresPerOutsideLine * pace, left);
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
