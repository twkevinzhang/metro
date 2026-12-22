namespace OpenCity.Sim;

/// <summary>People move in, find work and quit it, and what a trip to work does to them.</summary>
public sealed partial class SimWorld
{
    private readonly List<int> _vacant = [];

    private void MoveIn()
    {
        if (DemandR <= 0) return;
        // how far the search for commuters has come, for each road network
        var from = new Dictionary<int, int>();
        foreach (var b in Buildings)
        {
            if (b is null || b.Zone != ZoneType.Residential || b.Abandoned || !b.HasUtilities) continue;
            var room = b.Capacity - b.Occupants;
            if (room <= 0) continue;
            var n = Math.Min(room, Math.Max(1, b.Capacity * GrowthPace / 6));
            var comp = ComponentOf(b.AccessCell);
            var linked = LeadsOutside(comp);
            for (var k = 0; k < n; k++)
            {
                var worker = Rng.NextDouble() < WorkerShare;
                if (worker && linked && NextCommuter(from, comp) is var r and >= 0)
                {
                    People.Home[r] = b.Id;
                    People.LastDrive[r] = 0;
                    b.Occupants++;
                }
                else NewResident(b.Id, Residents.None, worker);
            }
        }
    }

    /// <summary>The next person who works on this road network, lives off the map and is at home just now, or -1.</summary>
    private int NextCommuter(Dictionary<int, int> from, int comp)
    {
        var p = People;
        for (var r = from.GetValueOrDefault(comp); r < p.Capacity; r++)
        {
            if (!p.Alive[r] || p.Home[r] != Residents.Outside || p.Job[r] < 0 || p.State[r] != ResidentState.Home) continue;
            if (ComponentOf(Buildings[p.Job[r]]!.AccessCell) != comp) continue;
            from[comp] = r + 1;
            return r;
        }
        from[comp] = p.Capacity;
        return -1;
    }

    private const double WorkerShare = 0.55;

    internal int NewResident(int home, int job, bool worker = true)
    {
        var r = People.Add(home, job, (short)Rng.Next(390, 511), (short)Rng.Next(990, 1111), worker);
        if (home >= 0) Buildings[home]!.Occupants++;
        if (job >= 0) Buildings[job]!.Occupants++;
        _departWork[People.WorkMinute[r]].Add(r);
        _departHome[People.HomeMinute[r]].Add(r);
        if (job >= 0) KeepOfficeHours(r, job);
        return r;
    }

    private void MatchJobs()
    {
        _vacant.Clear();
        foreach (var b in Buildings)
            if (b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone != ZoneType.Residential && b.HasUtilities && b.Occupants < b.Capacity && b.AccessCell >= 0)
                _vacant.Add(b.Id);

        var p = People;
        var outsideJobsLeft = IndustrySpecs.OutsideJobs - OutsideJobs;
        for (var r = 0; r < p.Capacity; r++)
        {
            if (!p.Alive[r] || !p.Worker[r] || p.Job[r] != Residents.None || p.Home[r] < 0) continue;
            var home = Buildings[p.Home[r]]!;
            var comp = ComponentOf(home.AccessCell);
            if (comp < 0) continue;
            var best = -1;
            var bestDist = int.MaxValue;
            for (var k = 0; k < 6 && _vacant.Count > 0; k++)
            {
                var idx = Rng.Next(_vacant.Count);
                var j = Buildings[_vacant[idx]]!;
                if (j.Occupants >= j.Capacity)
                {
                    _vacant[idx] = _vacant[^1];
                    _vacant.RemoveAt(_vacant.Count - 1);
                    continue;
                }
                if (ComponentOf(j.AccessCell) != comp) continue;
                var dist = j.Cell.ManhattanTo(home.Cell);
                if (dist < bestDist) { bestDist = dist; best = j.Id; }
            }
            if (best >= 0)
            {
                p.Job[r] = best;
                Buildings[best]!.Occupants++;
                KeepOfficeHours(r, best);
                p.UnemployedDays[r] = 0;
            }
            else if (_vacant.Count == 0 && LeadsOutside(comp) && outsideJobsLeft > 0 && Rng.NextDouble() < 0.25)
            {
                outsideJobsLeft--;
                p.Job[r] = Residents.Outside;
                p.UnemployedDays[r] = 0;
            }
        }

        // Commuters from outside fill what locals leave open.
        if (Unemployed > Population / 20) return;
        var left = OutsiderLimit - ExternalWorkers;
        var budget = Math.Min(40 * GrowthPace, left);
        foreach (var id in _vacant)
        {
            var j = Buildings[id]!;
            if (!LeadsOutside(ComponentOf(j.AccessCell))) continue;
            var room = (j.Capacity - j.Occupants) / 4;
            for (var k = 0; k < room && budget > 0; k++, budget--, left--) NewResident(Residents.Outside, id);
            if (budget <= 0) break;
        }
        HireByMetro(ref left);
    }

    /// <summary>A resident or commuter got where they were going, or failed to.</summary>
    private void FinishTrip(int token, bool failed, float travelPhysics)
    {
        if (token < 0) return;
        var p = People;
        if (!p.TryResolve(token, out var r)) return;
        var minutes = failed ? Specs.CommuteFailMinutes : travelPhysics * (float)SimClock.CalendarPerPhysics / 60f;
        if (p.Drives[r] && p.State[r] is (ResidentState.ToWork or ResidentState.ToHome)) p.LastDrive[r] = Math.Min(minutes, Specs.CommuteFailMinutes);
        switch (p.State[r])
        {
            case ResidentState.ToWork:
                p.State[r] = ResidentState.Work;
                p.LastCommute[r] = minutes;
                var bad = failed || minutes > Specs.CommuteFailMinutes;
                if (p.Job[r] >= 0 && !bad) Buildings[p.Job[r]]!.ArrivalsToday++;
                if (p.Job[r] >= 0) CountJobCommute(Buildings[p.Job[r]]!, minutes);
                if (p.Home[r] >= 0 && Buildings[p.Home[r]] is { } home)
                {
                    home.CommuteSumToday += Math.Min(minutes, Specs.CommuteFailMinutes);
                    home.CommuteCountToday++;
                }
                p.FailDays[r] = bad ? (byte)(p.FailDays[r] + 1) : (byte)0;
                if (p.FailDays[r] >= 3) QuitJob(r);
                break;
            case ResidentState.ToHome:
                p.State[r] = ResidentState.Home;
                if (p.Home[r] == Residents.Outside && p.Job[r] == Residents.None) RemoveResident(r);
                break;
            case ResidentState.ToShop:
                ArriveAtMall(r, failed);
                break;
            case ResidentState.FromShop:
                p.State[r] = ResidentState.Home;
                break;
        }
    }

    private void QuitJob(int r)
    {
        var p = People;
        if (p.Job[r] >= 0 && Buildings[p.Job[r]] is { } job) job.Occupants--;
        p.FailDays[r] = 0;
        p.LastDrive[r] = 0;
        if (p.Home[r] == Residents.Outside)
        {
            // off-map commuters simply stop coming
            p.Job[r] = Residents.None;
            if (p.State[r] != ResidentState.ToHome) RemoveResident(r);
            return;
        }
        p.Job[r] = Residents.None;
    }
}
