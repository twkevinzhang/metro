namespace OpenCity.Sim;

/// <summary>Fires and emergency calls, by the names the rest of the city knows them by; <see cref="Emergency"/> does the work.</summary>
public sealed partial class SimWorld
{
    /// <summary>Buildings burning right now.</summary>
    public IReadOnlyList<FireEvent> Fires => _civic.Emergency.Fires;
    /// <summary>The same, with buildings that caught fire from each other taken together.</summary>
    public IEnumerable<IReadOnlyList<Int2>> Blazes => _civic.Emergency.Blazes;
    public int FiresToday => _civic.Emergency.FiresToday;
    public int FiresOutToday => _civic.Emergency.FiresOutToday;
    /// <summary>Buildings lost to a fire no engine reached in time.</summary>
    public int BurnedToday => _civic.Emergency.BurnedToday;
    public int FiresYesterday => _civic.Emergency.FiresYesterday;
    public int FiresOutYesterday => _civic.Emergency.FiresOutYesterday;
    public int BurnedYesterday => _civic.Emergency.BurnedYesterday;
    /// <summary>Average game minutes from a fire starting to an engine arriving (0 if none arrived).</summary>
    public float FireResponseToday => _civic.Emergency.FireResponseToday;
    public float FireResponseYesterday => _civic.Emergency.FireResponseYesterday;
    /// <summary>Fire engines away from their station.</summary>
    public int FireEnginesOut => _civic.Emergency.FireEnginesOut;

    /// <summary>Emergency calls waiting for an ambulance right now.</summary>
    public IReadOnlyList<SickCall> Calls => _civic.Emergency.Calls;
    public int CallsToday => _civic.Emergency.CallsToday;
    public int TreatedToday => _civic.Emergency.TreatedToday;
    /// <summary>Calls no ambulance reached in time.</summary>
    public int MissedToday => _civic.Emergency.MissedToday;
    public int CallsYesterday => _civic.Emergency.CallsYesterday;
    public int TreatedYesterday => _civic.Emergency.TreatedYesterday;
    public int MissedYesterday => _civic.Emergency.MissedYesterday;
    /// <summary>What the people no ambulance reached in time cost the city yesterday. Not saved.</summary>
    public long UnsavedLossYesterday { get; private set; }
    /// <summary>Average game minutes from a call to the ambulance arriving (0 if none arrived).</summary>
    public float AmbulanceResponseToday => _civic.Emergency.AmbulanceResponseToday;
    public float AmbulanceResponseYesterday => _civic.Emergency.AmbulanceResponseYesterday;
    /// <summary>Ambulances away from their clinic.</summary>
    public int AmbulancesOut => _civic.Emergency.AmbulancesOut;
    /// <summary>Occupant-weighted average health of all homes, 0..1.</summary>
    public float HealthRate => _civic.Emergency.HealthRate;

    /// <summary>Fire risk of the building on a cell, 0..1 (0 where there is none).</summary>
    public float FireRiskAt(Int2 c) => BuildingOn(c) is { Kind: BuildingKind.Zoned } b ? b.FireRisk : 0;

    /// <summary>Health of the home on a cell, 0..1 (0 where there is none).</summary>
    public float HealthAt(Int2 c) => BuildingOn(c) is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential } b ? b.Health : 0;

    /// <summary>Estimated game minutes an engine needs from the nearest open fire station to the road at a cell, as traffic is now.</summary>
    public float FireMinutesAt(Int2 cell) => _civic.Emergency.FireMinutesAt(cell);

    /// <summary>Estimated game minutes an ambulance needs from the nearest open clinic to the road at a cell, as traffic is now.</summary>
    public float AmbulanceMinutesAt(Int2 cell) => _civic.Emergency.AmbulanceMinutesAt(cell);

    /// <summary>Sets a zoned building on fire right now (what the dice do on their own through the day).</summary>
    public bool StartFire(Int2 cell) => _civic.Emergency.StartFire(cell);

    /// <summary>Starts an emergency call at a zoned building right now (what the dice do on their own through the day).</summary>
    public bool StartCall(Int2 cell) => _civic.Emergency.StartCall(cell);

    /// <summary>Whether a vehicle hurries to a crime, a fire or somebody ill. Patrols that cruise and vehicles on their way back do not.</summary>
    public bool Hurries(in VehicleView v)
    {
        var who = TripOwner.Of(v.Tag);
        return who.Purpose switch
        {
            TripPurpose.Patrol => _civic.Safety.Chases(who.Id),
            TripPurpose.Fire or TripPurpose.Ambulance => _civic.Emergency.Answers(v.Kind, who.Id),
            _ => false,
        };
    }

    private void EmergencyDaily() => _civic.Emergency.CloseDay();

    private void EmergencyMinute(int minute)
    {
        if (minute % Emergency.AssessMinutes == 0)
        {
            _civic.AssessEmergency(Population, ConditionsNow());
            UpdateSickLeave();
        }
        _civic.Emergency.Minute(minute);
    }

    private void OnResponderArrive(byte kind, int id, bool failed) => _civic.Emergency.Arrived(kind, id, failed);

    private void RecallResponders(int stationId) => _civic.Emergency.Recall(stationId);
}
