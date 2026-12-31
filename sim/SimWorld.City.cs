namespace OpenCity.Sim;

/// <summary>The order in which the city does things: each step, each minute, and when the roads change.</summary>
public sealed partial class SimWorld
{
    internal void AfterRoadsChanged()
    {
        Roads.ForgetArterials();
        Roads.RampsFollow();
        var opened = LeaveLostRoads();
        ForgetCrosswalks();
        _components.Recompute();
        Traffic.OnRoadsChanged(MoveDoors);
        RecomputeUtilities();
        RecomputeCivic();
        BusesAfterRoadsChanged();
        // a terminal may have its stop at another door now
        if (Buses.Coaches.Count > 0) ForgetCrosswalks();
        if (opened) Transit.Buses.RoadsClosed(Clock.PhysicsSeconds);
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
        CoverHomes();
        CountHireable();
        Grow();
        MoveIn();
        Transit.AtOnce(MatchJobs);
        _restocking.Bulk = OpenWholesale is not null;
        // malls first: a park with goods in its yard serves them before a factory does, and what goes out of town takes the lorries that are left
        RestockMalls();
        SendFactoryFreight();
        SendParkFreight();
        LaySome();
        CityVersion++;
    }

    private void OnMinute(int minute)
    {
        ProtestMinute(minute);
        Transit.AtOnce(() => Life.CommuteMinute(minute));
        ServiceMinute(minute);
        if (minute % GarbageSpecs.DispatchMinutes == 0) DispatchGarbageTrucks();
        if (minute % 60 == 0 && minute != 0) Budget.PayHour();
        SafetyMinute(minute);
        EmergencyMinute(minute);
        LeisureMinute(minute);
        ShopTimesMinute(minute);
        Traffic.PassThrough(minute, Clock.PhysicsSeconds);
        BusMinute(minute);
        MetroMinute();
        Transit.AtOnce(() => Life.ShoppingMinute(minute));
        AirportMinute(minute);
        OutsidersMinute(minute);
        Life.OutingMinute(minute);
        EventMinute(minute);
        Crowd.Minute(minute);
        FairMinute(minute);
        NightMarketMinute(minute);
        WholesaleMinute(minute);
        _carpool.Minute();
    }
}
