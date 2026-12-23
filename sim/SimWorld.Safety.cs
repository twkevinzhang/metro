namespace OpenCity.Sim;

/// <summary>Crime and patrols, by the names the rest of the city knows them by; <see cref="Safety"/> does the work.</summary>
public sealed partial class SimWorld
{
    public const int PatrolSampleTicks = Safety.PatrolSampleTicks;

    private readonly List<(int owner, int cell)> _located = [];
    private readonly List<(int car, int cell)> _patrolsOnRoad = [];

    /// <summary>Crimes in progress right now.</summary>
    public IReadOnlyList<CrimeEvent> Crimes => _civic.Safety.Crimes;
    public int CrimesToday => _civic.Safety.CrimesToday;
    public int CaughtToday => _civic.Safety.CaughtToday;
    public int CrimesYesterday => _civic.Safety.CrimesYesterday;
    public int CaughtYesterday => _civic.Safety.CaughtYesterday;
    /// <summary>Tax the city went without last month because of thefts nobody stopped.</summary>
    public long TheftLossYesterday { get; internal set; }
    /// <summary>Occupant-weighted average crime of all zoned buildings, 0..1.</summary>
    public float CrimeRate => _civic.Safety.CrimeRate;
    /// <summary>Patrol cars on duty.</summary>
    public int PatrolCarsOut => _civic.Safety.CarsOut;

    /// <summary>Crime of the building on a cell, 0..1 (0 where there is none).</summary>
    public float CrimeAt(Int2 c) => BuildingOn(c) is { Kind: BuildingKind.Zoned } b ? b.Crime : 0;

    /// <summary>How recently a patrol car came within <see cref="CivicSpecs.PatrolSight"/> cells: 1 = just now, 0 = not for three game hours.</summary>
    public float PatrolAt(Int2 c) => _civic.Safety.PatrolAt(c);

    /// <summary>Starts a crime at a zoned building right now (what the dice do on their own through the day).</summary>
    public bool StartCrime(Int2 cell, byte kind) => _civic.Safety.StartCrime(cell, kind);

    private void SafetyDaily() => _civic.Safety.CloseDay();

    private void SafetyMinute(int minute) => _civic.Safety.Minute(minute);

    private void StepPatrols()
    {
        if (PatrolCarsOut == 0) return;
        Traffic.Locate(KindPolice, _located);
        _patrolsOnRoad.Clear();
        foreach (var (owner, cell) in _located) _patrolsOnRoad.Add((TripOwner.Of(owner).Id, cell));
        _civic.Safety.StepPatrols(_patrolsOnRoad);
    }

    private void OnPatrolArrive(int id, bool failed) => _civic.Safety.Arrived(id, failed);

    private void RecallPatrols(int stationId) => _civic.Safety.Recall(stationId);
}
