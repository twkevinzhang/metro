namespace OpenCity.Sim;

/// <summary>Heads in the city: who lives there, who of them works or would like to, who comes in from outside, and who works out there.</summary>
public readonly record struct Census(int Population, int Employed, int Unemployed, int Outsiders, int OutsideJobs);

/// <summary>What is kept of a person in a save. Whoever is on the way or in a shop is kept as being where the trip began, or at home.</summary>
/// <param name="Drive">See <see cref="Residents.LastDrive"/>.</param>
/// <param name="WaitingSince">See <see cref="Residents.WaitingSince"/>.</param>
/// <param name="Token">Who it is, for whoever has something of theirs to keep as well. Not kept itself: they are somebody else after loading.</param>
public readonly record struct SavedResident(int Home, int Job, short WorkMinute, short HomeMinute, bool Worker, ResidentState State, float Drive,
    Schooling Schooled = Schooling.None, byte StudyDays = 0, bool Enrolled = false, int WaitingSince = -1, int Token = -1, float Commute = 0, ShopMode? WorkRide = null);

/// <summary>
/// What the people in the city do: they move in, find work, go there and back, go shopping, give up their job, move away.
/// Where a trip goes is decided here; how it is made, and how long that takes, is not.
/// </summary>
/// <param name="staff">Who lives or works in each building, by its number.</param>
/// <param name="commutes">What the way to a job somebody might take would be like.</param>
/// <param name="report">Told of everything that somebody else has to act on.</param>
public sealed partial class ResidentLife(Residents people, IBuildings buildings, IReadOnlyList<StaffState?> staff, RoadComponents components, SimClock clock, ICommutes commutes, Action<ResidentEvent> report)
{
    private const int MinutesPerDay = 1440;

    /// <summary>By minute of the day: who sets out for work and for home then. Those who have left or changed their hours are dropped when their minute comes.</summary>
    private readonly List<int>[] _departWork = NewBuckets<int>(), _departHome = NewBuckets<int>();
    /// <summary>By minute of the day: who sets out for which mall, or with <see cref="Residents.None"/> has been in one for long enough.</summary>
    private readonly List<(int Resident, int Mall)>[] _shop = NewBuckets<(int, int)>();
    /// <summary>People who have been given hours so far: each gets the next ones.</summary>
    private int _hoursGiven;

    private static List<T>[] NewBuckets<T>()
    {
        var b = new List<T>[MinutesPerDay];
        for (var i = 0; i < b.Length; i++) b[i] = [];
        return b;
    }

    /// <summary>The road networks a building has a door on, each once.</summary>
    private IEnumerable<int> NetworksOf(int building) => buildings.Lot(building).Doors.Select(d => components.Of(d.Cell)).Where(n => n >= 0).Distinct();

    /// <summary>Somebody new, with the working hours that are next in turn.</summary>
    /// <param name="home">Building or <see cref="Residents.Outside"/>.</param>
    /// <param name="job">Building or <see cref="Residents.None"/>.</param>
    public int Add(int home, int job, bool worker = true)
    {
        var n = _hoursGiven++;
        var r = people.Add(home, job, Between(ResidentSpecs.WorkFrom, ResidentSpecs.WorkTo, Turns.Of(n)), Between(ResidentSpecs.HomeFrom, ResidentSpecs.HomeTo, Turns.Other(n)), worker);
        Settle(r);
        if (job >= 0) KeepOfficeHours(r, job);
        return r;
    }

    /// <summary>The minute at this share of the way from one to the other, both included.</summary>
    private static short Between(int from, int to, double share) => (short)(from + (int)(share * (to - from + 1)));

    private void Settle(int r)
    {
        if (people.Home[r] >= 0) staff[people.Home[r]]!.Occupants++;
        if (people.Job[r] >= 0) staff[people.Job[r]]!.Occupants++;
        _departWork[people.WorkMinute[r]].Add(r);
        _departHome[people.HomeMinute[r]].Add(r);
    }

    /// <summary>Headquarters start the day together, whatever hours their staff kept before.</summary>
    private void KeepOfficeHours(int r, int job)
    {
        if (buildings.Lot(job).Industry != IndustryKind.Headquarters) return;
        var minute = Between(ResidentSpecs.HeadquartersWorkFrom, ResidentSpecs.HeadquartersWorkTo, Turns.Of(_hoursGiven++));
        if (people.WorkMinute[r] == minute) return;
        people.WorkMinute[r] = minute;
        _departWork[minute].Add(r);
    }

    private void Remove(int r)
    {
        if (people.State[r] == ResidentState.Park) report(new LeftPark(people.ParkAt[r]));
        if (people.Job[r] >= 0 && staff[people.Job[r]] is { } job) job.Occupants--;
        if (people.Home[r] >= 0 && staff[people.Home[r]] is { } home) home.Occupants--;
        report(new LeftCity(people.Token(r)));
        people.Remove(r);
    }

    private void Quit(int r)
    {
        if (people.Job[r] >= 0 && staff[people.Job[r]] is { } job) job.Occupants--;
        people.FailDays[r] = 0;
        people.ForgetWay(r);
        people.Job[r] = Residents.None;
        // off-map commuters simply stop coming; one on the way home, by a mall or not, gets there first
        if (people.Home[r] == Residents.Outside && people.State[r] is not (ResidentState.ToHome or ResidentState.ToShop or ResidentState.Shop or ResidentState.FromShop)) Remove(r);
    }

    /// <summary>A building is given up: its residents move away, its staff lose their jobs.</summary>
    public void Evict(int id)
    {
        if (buildings.Lot(id).Kind != BuildingKind.Zoned || staff[id]!.Occupants == 0) return;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r]) continue;
            if (people.Home[r] == id) Remove(r);
            else if (people.Job[r] == id)
            {
                if (people.Home[r] == Residents.Outside) Remove(r);
                else
                {
                    people.Job[r] = Residents.None;
                    people.ForgetWay(r);
                }
            }
        }
        staff[id]!.Occupants = 0;
    }

    /// <summary>Sends staff away until no more than this many are left.</summary>
    public void LayOff(int id, int keep)
    {
        for (var r = 0; r < people.Capacity && staff[id]!.Occupants > keep; r++)
            if (people.Alive[r] && people.Job[r] == id) Quit(r);
    }

    /// <summary>Residents move away until no more than this many are left; the last to come go first.</summary>
    public void MoveOut(int id, int keep)
    {
        for (var r = people.Capacity - 1; r >= 0 && staff[id]!.Occupants > keep; r--)
            if (people.Alive[r] && people.Home[r] == id) Remove(r);
    }

    public Census Count()
    {
        int pop = 0, employed = 0, unemployed = 0, outsiders = 0, outsideJobs = 0;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r]) continue;
            if (people.Home[r] == Residents.Outside) { outsiders++; continue; }
            pop++;
            if (!people.Worker[r]) continue;
            if (people.Job[r] == Residents.None) unemployed++;
            else employed++;
            if (people.Job[r] == Residents.Outside) outsideJobs++;
        }
        return new(pop, employed, unemployed, outsiders, outsideJobs);
    }

    /// <summary>
    /// Per building id: how many people are inside right now, and how many who live there look for work.
    /// People on the road are nowhere.
    /// </summary>
    public void CountByBuilding(ref int[] inside, ref int[] jobless)
    {
        if (inside.Length < buildings.Count) inside = new int[buildings.Count];
        if (jobless.Length < buildings.Count) jobless = new int[buildings.Count];
        Array.Clear(inside);
        Array.Clear(jobless);
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r]) continue;
            if (people.Home[r] >= 0 && people.Worker[r] && people.Job[r] == Residents.None) jobless[people.Home[r]]++;
            var at = people.State[r] switch
            {
                ResidentState.Home => people.Home[r],
                ResidentState.Work => people.Job[r],
                ResidentState.Shop => people.ShopAt[r],
                ResidentState.Park => people.ParkAt[r],
                _ => -1,
            };
            if (at >= 0) inside[at]++;
        }
    }

    // ---- saving ----

    public IEnumerable<SavedResident> Capture()
    {
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Alive[r]) continue;
            // travellers are saved as being at their trip's origin
            var state = people.State[r] switch
            {
                ResidentState.ToWork => ResidentState.Home,
                ResidentState.ToHome => ResidentState.Work,
                ResidentState.ToShop or ResidentState.Shop or ResidentState.FromShop => ResidentState.Home,
                ResidentState.ToPark or ResidentState.Park or ResidentState.FromPark => ResidentState.Home,
                var x => x,
            };
            yield return new(people.Home[r], people.Job[r], people.WorkMinute[r], people.HomeMinute[r], people.Worker[r], state, people.LastDrive[r],
                people.Schooled[r], people.StudyDays[r], people.Enrolled[r], people.WaitingSince[r], people.Token(r), people.LastCommute[r], people.WorkRide[r]);
        }
    }

    /// <summary>People on their way to work, by workplace. After loading they are at home and do not set out again today, so nobody is waiting for them.</summary>
    public Dictionary<int, int> OnTheWayToWork()
    {
        var travelling = new Dictionary<int, int>();
        for (var r = 0; r < people.Capacity; r++)
            if (people.Alive[r] && people.State[r] == ResidentState.ToWork && people.Job[r] >= 0) travelling[people.Job[r]] = travelling.GetValueOrDefault(people.Job[r]) + 1;
        return travelling;
    }

    /// <summary>Brings back one person from a save, in the order they were captured in. Returns their token.</summary>
    public int Restore(in SavedResident d)
    {
        var r = people.Add(d.Home, d.Job, d.WorkMinute, d.HomeMinute, d.Worker);
        people.State[r] = d.State;
        people.LastDrive[r] = d.Drive;
        // without these every firm would seem as near as it is on empty roads, and thousands change jobs at once
        (people.LastCommute[r], people.WorkRide[r]) = (d.Commute, d.WorkRide);
        (people.Schooled[r], people.StudyDays[r], people.Enrolled[r], people.WaitingSince[r]) = (d.Schooled, d.StudyDays, d.Enrolled, d.WaitingSince);
        Settle(r);
        return people.Token(r);
    }
}
