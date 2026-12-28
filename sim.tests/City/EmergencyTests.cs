using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class EmergencyTests
{
    private const int Minute = SimClock.TicksPerGameMinute;
    private static readonly Int2 StationLot = new(60, 81);

    /// <summary>A street with a few powered, watered homes on it, and maybe a fire station or clinic at its west end.</summary>
    private static SimWorld Village(BuildingKind? station = null)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(new Int2(50, 80), new Int2(110, 80), 2));
        Assert.True(w.PlaceUtility(new Int2(52, 81), BuildingKind.PowerPlant));
        Assert.True(w.PlaceUtility(new Int2(55, 81), BuildingKind.WaterPump));
        if (station is { } kind) Assert.True(w.PlaceUtility(StationLot, kind));
        w.PaintZone(new Int2(64, 79), new Int2(100, 79), ZoneType.Residential);
        w.PaintZone(new Int2(104, 81), new Int2(110, 81), ZoneType.Industrial); // people only come where there is work
        w.Prebuild(60);
        return w;
    }

    private static Building FarHome(SimWorld w) =>
        w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Occupants: > 0 }).Select(b => b!).MaxBy(b => b.Cell.X)!;

    private static int OnRoad(SimWorld w, byte kind)
    {
        var views = new List<VehicleView>();
        w.SnapshotVehicles(views);
        return views.Count(v => v.Kind == kind);
    }

    [Fact]
    public void Fire_NearAStation_IsAttendedAndPutOut()
    {
        var w = Village(BuildingKind.FireStation);
        var home = FarHome(w);
        Assert.True(w.StartFire(home.Cell));
        Assert.False(w.StartFire(home.Cell));
        Assert.Equal(new FireEvent(home.Cell, (int)w.Clock.Tick, false), Assert.Single(w.Fires));
        bool driving = false, attended = false;
        for (var i = 0; i < 60 * Minute && w.Fires.Count > 0; i++)
        {
            w.Step();
            driving |= OnRoad(w, SimWorld.KindFireEngine) == 1 && w.FireEnginesOut == 1;
            attended |= w.Fires.Count > 0 && w.Fires[0].Attended;
        }
        Assert.True(driving);
        Assert.True(attended);
        Assert.Empty(w.Fires);
        Assert.Same(home, w.BuildingOn(home.Cell));
        Assert.Equal((1, 1, 0), (w.FiresToday, w.FiresOutToday, w.BurnedToday));
        Assert.InRange(w.FireResponseToday, 0.5f, 30f);
        // the engine drives back and is free again
        for (var i = 0; i < 30 * Minute; i++) w.Step();
        Assert.Equal(0, w.FireEnginesOut);
        Assert.Equal(0, OnRoad(w, SimWorld.KindFireEngine));
    }

    [Fact]
    public void Fire_NobodyReaches_BurnsTheBuildingDown()
    {
        var w = Village();
        var home = FarHome(w);
        Assert.False(w.StartFire(new Int2(64, 120)));
        Assert.True(w.StartFire(home.Cell));
        for (var i = 0; i < (Specs.FireBurnMinutes - 2) * Minute; i++) w.Step();
        Assert.Single(w.Fires);
        Assert.Same(home, w.BuildingOn(home.Cell));
        for (var i = 0; i < 3 * Minute; i++) w.Step();
        Assert.Empty(w.Fires);
        Assert.NotSame(home, w.BuildingOn(home.Cell));
        Assert.Equal(ZoneType.Residential, w.Zones[Grid.Index(home.Cell)]);
        Assert.Equal((1, 0, 1), (w.FiresToday, w.FiresOutToday, w.BurnedToday));
        Assert.Equal(0, w.FireResponseToday);
    }

    [Fact]
    public void Call_IsTreatedByAnAmbulance_OrMissedWithoutOne()
    {
        var w = Village(BuildingKind.Clinic);
        var home = FarHome(w);
        Assert.True(w.StartCall(home.Cell));
        Assert.Equal(new SickCall(home.Cell, (int)w.Clock.Tick), Assert.Single(w.Calls));
        var driving = false;
        for (var i = 0; i < 60 * Minute && w.Calls.Count > 0; i++)
        {
            w.Step();
            driving |= OnRoad(w, SimWorld.KindAmbulance) == 1;
        }
        Assert.True(driving);
        Assert.Empty(w.Calls);
        Assert.Equal((1, 1, 0), (w.CallsToday, w.TreatedToday, w.MissedToday));
        Assert.InRange(w.AmbulanceResponseToday, 0.5f, 30f);
        Assert.Equal(1, w.AmbulancesOut);
        for (var i = 0; i < (Specs.TreatMinutes + 30) * Minute; i++) w.Step();
        Assert.Equal(0, w.AmbulancesOut);

        var alone = Village();
        Assert.True(alone.StartCall(FarHome(alone).Cell));
        for (var i = 0; i < (Specs.CallWaitMinutes + 1) * Minute; i++) alone.Step();
        Assert.Empty(alone.Calls);
        Assert.Equal((1, 0, 1), (alone.CallsToday, alone.TreatedToday, alone.MissedToday));
    }

    /// <summary>An ambulance comes to where people work as well.</summary>
    [Fact]
    public void CallFromAFirm_IsTreatedLikeAnyOther()
    {
        var w = Village(BuildingKind.Clinic);
        var firm = MallTown.Grow(w, new(90, 81), ZoneType.Commercial, 1);
        Assert.True(w.StartCall(firm.Cell));
        for (var i = 0; i < 60 * Minute && w.Calls.Count > 0; i++) w.Step();
        Assert.Equal((1, 1, 0, 0), (w.CallsToday, w.TreatedToday, w.MissedToday, firm.CivicState.Unsaved));
    }

    [Fact]
    public void ResponseMinutes_AreFiniteNearAStation_InfiniteWithout()
    {
        var w = Village(BuildingKind.FireStation);
        var home = FarHome(w);
        var near = w.FireMinutesAt(new Int2(64, 79));
        var far = w.FireMinutesAt(home.Cell);
        Assert.True(float.IsFinite(far));
        Assert.True(near > 0 && far > near);
        Assert.Equal(far, w.FireMinutesAt(new Int2(home.Cell.X, 80)));
        // a clinic is a different service
        Assert.Equal(float.PositiveInfinity, w.AmbulanceMinutesAt(home.Cell));
        Assert.Equal(float.PositiveInfinity, w.FireMinutesAt(new Int2(64, 120)));

        Assert.True(w.Bulldoze(StationLot, StationLot));
        Assert.Equal(float.PositiveInfinity, w.FireMinutesAt(home.Cell));
    }

    [Fact]
    public void RemovingTheStation_RecallsItsVehicles()
    {
        var w = Village(BuildingKind.FireStation);
        Assert.True(w.StartFire(FarHome(w).Cell));
        for (var i = 0; i < 15 * Minute && OnRoad(w, SimWorld.KindFireEngine) == 0; i++) w.Step();
        Assert.Equal(1, OnRoad(w, SimWorld.KindFireEngine));
        Assert.Equal(1, w.FireEnginesOut);

        Assert.True(w.Bulldoze(StationLot, StationLot));
        Assert.Equal(0, w.FireEnginesOut);
        Assert.Equal(0, OnRoad(w, SimWorld.KindFireEngine));
        for (var i = 0; i < 20 * Minute; i++) w.Step();
        Assert.Equal(0, w.FireEnginesOut);
        Assert.False(Assert.Single(w.Fires).Attended);
    }

    [Fact]
    public void Town_RiskAndHealth_FollowTheStations_AndSurviveASave()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(600);
        w.RecomputeCivic();
        Assert.True(w.NeedsServices);
        var zoned = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false }).Select(b => b!).ToList();
        var homes = zoned.Where(b => b.Zone == ZoneType.Residential).ToList();
        Assert.All(zoned, b => Assert.InRange(b.FireRisk, 0f, 1f));
        Assert.True(zoned.Where(b => w.FireAt(b.Cell) == 0).Average(b => b.FireRisk) > zoned.Where(b => w.FireAt(b.Cell) > 0).Average(b => b.FireRisk) + 0.05f);
        Assert.True(zoned.Where(b => b.Zone == ZoneType.Industrial).Average(b => b.FireRisk) > homes.Average(b => b.FireRisk));
        Assert.True(homes.Where(b => w.ClinicAt(b.Cell) > 0).Average(b => b.Health) > homes.Where(b => w.ClinicAt(b.Cell) == 0).Average(b => b.Health) + 0.03f);
        Assert.Equal(zoned[0].FireRisk, w.FireRiskAt(zoned[0].Cell));
        Assert.Equal(homes[0].Health, w.HealthAt(homes[0].Cell));
        Assert.InRange(w.HealthRate, 0.2f, 0.99f);

        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var l = SaveGame.Load(ms);
        Assert.Equal(w.HealthRate, l.HealthRate, 4);
        foreach (var b in zoned)
        {
            Assert.Equal(b.FireRisk, l.Buildings[b.Id]!.FireRisk, 4);
            Assert.Equal(b.Health, l.Buildings[b.Id]!.Health, 4);
        }
        Assert.Empty(l.Fires);
        Assert.Empty(l.Calls);
        Assert.True(float.IsFinite(l.FireMinutesAt(homes[0].Cell)));

        // through the day fires break out and calls come in, and most are answered
        for (var i = 0; i < 600 * Minute; i++) w.Step();
        Assert.InRange(w.FiresToday, 1, 12);
        Assert.InRange(w.CallsToday, 4, 40);
        // one clinic for the whole town: at least half of a handful of calls (the count shifts with any change to traffic)
        Assert.True(w.TreatedToday * 2 >= w.CallsToday);
        Assert.True(w.BurnedToday * 2 <= w.FiresToday);
    }

    [Fact]
    public void Village_HasNoFireRisk_AndNoEvents()
    {
        var w = Village();
        Assert.False(w.NeedsServices);
        for (var i = 0; i < 300 * Minute; i++) w.Step();
        Assert.All(w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned }), b => Assert.Equal(0, b!.FireRisk));
        Assert.Equal(0, w.FiresToday + w.CallsToday);
        Assert.InRange(w.HealthRate, 0.7f, 1f);
    }
}
