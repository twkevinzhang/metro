namespace OpenCity.Sim;

/// <summary>The order in which the city does things: each step, each minute, and when the roads change.</summary>
public sealed partial class SimWorld
{
    internal void AfterRoadsChanged()
    {
        _highwayDistance = null;
        var gates = _gates.ToArray();
        FindGates();
        _components.Recompute();
        GatesAfterRoadsChanged(gates);
        Traffic.OnRoadsChanged();
        foreach (var b in Buildings)
            if (b is not null) b.AccessCell = FindAccess(b);
        RecomputeUtilities();
        RecomputeCivic();
        BusesAfterRoadsChanged();
        CityVersion++;
    }

    /// <summary>Run city growth without traffic (used to hand the player a grown sample town).</summary>
    public void Prebuild(int citySteps)
    {
        for (var i = 0; i < citySteps; i++) CityStep();
    }

    private void CityStep()
    {
        FreightDestinations.Clear();
        RecomputeUtilities();
        KeepShopTimes();
        UpdateDemand();
        if (CoverHomes()) RevalueLand();
        Grow();
        MoveIn();
        MatchJobs();
        SendFreight();
        RestockMalls();
        CityVersion++;
    }

    private void OnMinute(int minute)
    {
        var p = People;
        var now = Clock.PhysicsSeconds;
        _departWork[minute].RemoveAll(r => !p.Alive[r] || p.WorkMinute[r] != minute);
        _departHome[minute].RemoveAll(r => !p.Alive[r] || p.HomeMinute[r] != minute);
        foreach (var r in _departWork[minute])
        {
            if (!p.Alive[r] || p.WorkMinute[r] != minute || p.Job[r] == Residents.None) continue;
            if (p.Job[r] >= 0) Buildings[p.Job[r]]!.DueToday++;
            if (p.State[r] != ResidentState.Home) continue;
            p.State[r] = ResidentState.ToWork;
            StartTrip(r, p.Home[r], p.Job[r], p.Home[r] == Residents.Outside ? KindCommuter : KindCar, now);
        }
        foreach (var r in _departHome[minute])
        {
            if (!p.Alive[r] || p.HomeMinute[r] != minute || p.State[r] != ResidentState.Work) continue;
            p.State[r] = ResidentState.ToHome;
            StartTrip(r, p.Job[r], p.Home[r], p.Home[r] == Residents.Outside ? KindCommuter : KindCar, now);
        }
        if (minute % GarbageSpecs.DispatchMinutes == 0) DispatchGarbageTrucks();
        if (minute % 60 == 0 && minute != 0) Budget.PayHour();
        SafetyMinute(minute);
        EmergencyMinute(minute);
        LeisureMinute(minute);
        ShopTimesMinute(minute);
        ThroughTraffic(minute);
        BusMinute(minute);
        MetroMinute();
        ShoppingMinute(minute, now);
        CarsLeave();
    }
}
