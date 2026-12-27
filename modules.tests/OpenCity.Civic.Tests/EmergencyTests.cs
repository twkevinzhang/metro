namespace OpenCity.Sim.Tests;

public class EmergencyTests
{
    private static readonly Int2 Scene = new(70, 81);

    [Fact]
    public void Health_SuffersFromTrashDryTapsAndPlants_AndGainsFromParks()
    {
        var t = new Town { People = new(5_000, 5_000, 0, 0) };
        int home = t.AddHome(70), plain = t.AddHome(100);
        var h = t.Houses[home]!;
        (h.TrashPile, h.Watered, h.Sewered) = (true, false, false);
        t.LookOver();
        Assert.Equal(0.6f - 0.2f - 0.1f - 0.1f, t.States[home]!.Health, 5);
        Assert.Equal(0.6f, t.States[plain]!.Health, 5);
        Assert.Equal(0.4f, t.Civic.Emergency.HealthRate, 5);

        var plant = t.AddZoned(ZoneType.Industrial, 103);
        t.Houses[plant]!.Pollution = 1;
        t.LookOver();
        Assert.Equal(0.6f - 0.15f / 4, t.States[plain]!.Health, 5);
        t.Houses[plant]!.Abandoned = true;
        t.Add(BuildingKind.LargePark, 100, 82, size: 2);
        t.Add(BuildingKind.Clinic, 90, size: 2);
        t.LookOver();
        Assert.Equal(1f, t.States[plain]!.Health, 5); // 0.6 + 0.3 + 0.1 at most
    }

    [Fact]
    public void HomesThatNeverGoOut_LoseTheirLeisureSlowly()
    {
        var s = new CivicState();
        Assert.Equal((1f, 1f), (s.Leisure, s.OutShareYesterday));
        for (var day = 0; day < 5; day++) CivicServices.CloseOutings(s, parkNear: false, wentOut: 0, occupants: 20);
        Assert.Equal(0.32768f, s.Leisure, 4); // below 0.35 within five days
        Assert.Equal(0f, s.OutShareYesterday);
        CivicServices.CloseOutings(s, parkNear: false, wentOut: 5, occupants: 20);
        Assert.Equal(0.25f, s.OutShareYesterday);
        CivicServices.CloseOutings(s, parkNear: true, wentOut: 0, occupants: 20); // a park next door is as good as going
        Assert.Equal(1f, s.OutShareYesterday);
        CivicServices.CloseOutings(s, parkNear: false, wentOut: 30, occupants: 20);
        Assert.Equal(1f, s.OutShareYesterday);
        var before = s.Leisure;
        CivicServices.CloseOutings(s, parkNear: false, wentOut: 0, occupants: 0); // an empty home misses nothing
        Assert.True(s.Leisure > before);
    }

    /// <summary>Or the day a village becomes a town, health would fall all at once for outings nobody had to make.</summary>
    [Fact]
    public void InAVillage_LeisureNeverFalls_ButStillRecovers()
    {
        var s = new CivicState();
        for (var day = 0; day < 5; day++) CivicServices.CloseOutings(s, parkNear: false, wentOut: 0, occupants: 20, town: false);
        Assert.Equal((1f, 0f), (s.Leisure, s.OutShareYesterday));
        s.Leisure = 0.5f;
        CivicServices.CloseOutings(s, parkNear: false, wentOut: 0, occupants: 20, town: false);
        Assert.Equal(0.5f, s.Leisure);
        CivicServices.CloseOutings(s, parkNear: true, wentOut: 0, occupants: 20, town: false);
        Assert.Equal(0.6f, s.Leisure, 5);
    }

    [Theory]
    [InlineData(5_000, 0.6f - 0.2f)]
    [InlineData(100, 0.6f + 0.3f)] // a village misses neither its clinic nor its outings
    public void Health_FallsWithLeisure_InATown(int heads, float health)
    {
        var t = new Town { People = new(heads, heads, 0, 0) };
        int stuck = t.AddHome(70), fine = t.AddHome(100);
        t.States[stuck]!.Leisure = 0;
        t.LookOver();
        Assert.Equal(health, t.States[stuck]!.Health, 5);
        Assert.Equal(0.2f, t.States[fine]!.Health - t.States[stuck]!.Health + (heads < 1000 ? 0.2f : 0), 5);
    }

    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(0.9f, 0.02f)]
    [InlineData(0.6f, 0.08f)]
    [InlineData(0.1f, 0.1f)]
    public void SickLeave_FollowsHealth(float health, float share) => Assert.Equal(share, CivicServices.SickLeave(new() { Health = health }), 5);

    [Fact]
    public void FireRisk_GrowsWithHeightTradeAndBlight_AndAStationTakesItDown()
    {
        var t = new Town { People = new(5_000, 5_000, 0, 0) };
        int home = t.AddHome(70), shop = t.AddZoned(ZoneType.Commercial, 90), plant = t.AddZoned(ZoneType.Industrial, 110);
        t.Houses[home]!.Level = 3;
        t.LookOver();
        Assert.Equal(0.45f, t.States[home]!.FireRisk, 5);
        Assert.Equal(0.40f, t.States[shop]!.FireRisk, 5);
        Assert.Equal(0.55f, t.States[plant]!.FireRisk, 5);

        var ruin = t.AddHome(72);
        t.Houses[ruin]!.Abandoned = true;
        t.Add(BuildingKind.FireStation, 108, size: 2);
        t.LookOver();
        Assert.Equal(0.55f, t.States[home]!.FireRisk, 5);
        Assert.Equal(0.35f + 0.1f + 0.4f, t.States[ruin]!.FireRisk, 5);
        Assert.Equal(0.15f, t.States[plant]!.FireRisk, 5);
    }

    [Fact]
    public void Dice_FireBeforeCall_AndOnlyInATown()
    {
        var t = new Town();
        t.AddHome(70);
        t.LookOver();
        t.Civic.Emergency.Minute(1);
        Assert.Empty(t.Emergencies.Throws);

        t.People = new(5_000, 5_000, 0, 0);
        t.LookOver();
        t.Emergencies.Doubles.Enqueue(0); // there is a fire
        t.Emergencies.Doubles.Enqueue(0.5); // here
        t.Emergencies.Doubles.Enqueue(0.999); // there is no call
        t.Civic.Emergency.Minute(1);
        Assert.Equal(["double", "double", "double"], t.Emergencies.Throws);
        Assert.Equal((1, 0), (t.Civic.Emergency.FiresToday, t.Civic.Emergency.CallsToday));
        Assert.Empty(t.Streets.Throws);
    }

    [Fact]
    public void Fire_NobodyReaches_TakesTheBuildingOnce()
    {
        var t = new Town();
        var home = t.AddHome(70);
        Assert.False(t.Civic.Emergency.StartFire(new(71, 81)));
        Assert.True(t.Civic.Emergency.StartFire(Scene));
        Assert.False(t.Civic.Emergency.StartFire(Scene));
        t.AtMinute(119);
        t.Civic.Emergency.Minute(119);
        Assert.Empty(t.Orders);
        t.AtMinute(120);
        t.Civic.Emergency.Minute(120);
        t.AtMinute(121);
        t.Civic.Emergency.Minute(121);
        Assert.Equal(new ServiceOrder.BurnedDown(home), Assert.Single(t.Orders));
        Assert.Empty(t.Civic.Emergency.Fires);
        Assert.Equal((1, 0, 1), (t.Civic.Emergency.FiresToday, t.Civic.Emergency.FiresOutToday, t.Civic.Emergency.BurnedToday));

        t.Civic.Emergency.CloseDay();
        Assert.Equal((0, 1, 0, 1), (t.Civic.Emergency.FiresToday, t.Civic.Emergency.FiresYesterday, t.Civic.Emergency.BurnedToday, t.Civic.Emergency.BurnedYesterday));
    }

    /// <summary>Runs the minutes on up to and including the last.</summary>
    private static void Burn(Town t, int first, int last)
    {
        for (var m = first; m <= last; m++)
        {
            t.AtMinute(m);
            t.Civic.Emergency.Minute(m);
        }
    }

    [Fact]
    public void Fire_NobodyReaches_SpreadsFromDoorToDoor_ToFourBuildingsAtMost()
    {
        var t = new Town();
        for (var x = 70; x < 80; x++) t.AddHome(x);
        t.Civic.Emergency.StartFire(Scene);
        Burn(t, 0, 59);
        Assert.Single(t.Civic.Emergency.Fires);
        Burn(t, 60, 60);
        Assert.Equal([70, 71], t.Civic.Emergency.Fires.Select(f => f.Cell.X).Order());
        Burn(t, 61, 180);
        Assert.Equal([72, 73], t.Civic.Emergency.Fires.Select(f => f.Cell.X).Order());
        Assert.Equal([72, 73], Assert.Single(t.Civic.Emergency.Blazes).Select(c => c.X).Order());
        Burn(t, 181, 600);
        Assert.Equal((4, 4), (t.Civic.Emergency.FiresToday, t.Civic.Emergency.BurnedToday));
        Assert.Empty(t.Civic.Emergency.Fires);
        Assert.Empty(t.Civic.Emergency.Blazes);
        // nothing of it was left to chance
        Assert.Empty(t.Emergencies.Throws);
    }

    [Fact]
    public void Fire_StopsAtStreetsOpenLandAndPublicBuildings()
    {
        var t = new Town();
        t.AddHome(70);
        t.AddHome(70, 79); // across the street
        t.AddHome(72); // beyond an empty lot
        t.Add(BuildingKind.SmallPark, 70, 82);
        t.AddHome(71, 82); // corner to corner
        t.Civic.Emergency.StartFire(Scene);
        Burn(t, 0, 300);
        Assert.Equal((1, 1), (t.Civic.Emergency.FiresToday, t.Civic.Emergency.BurnedToday));
    }

    [Fact]
    public void Fire_TakesTheNeighbourMostAtRiskFirst()
    {
        var t = new Town { People = new(5_000, 5_000, 0, 0) };
        t.AddHome(69);
        t.AddHome(70);
        t.AddZoned(ZoneType.Industrial, 71);
        t.LookOver();
        t.Emergencies.Doubles.Enqueue(1);
        t.Civic.Emergency.StartFire(Scene);
        t.AtMinute(60);
        t.Civic.Emergency.Minute(60);
        Assert.Contains(t.Civic.Emergency.Fires, f => f.Cell == new Int2(71, 81));
        Assert.DoesNotContain(t.Civic.Emergency.Fires, f => f.Cell == new Int2(69, 81));
    }

    [Fact]
    public void Fire_WithAnEngineAtIt_DoesNotSpread()
    {
        var t = new Town();
        t.AddHome(70);
        t.AddHome(71);
        t.Add(BuildingKind.FireStation, 66, size: 2);
        t.Civic.Emergency.StartFire(Scene);
        Burn(t, 0, 50);
        t.Civic.Emergency.Arrived(VehicleKinds.FireEngine, 0, failed: false);
        Burn(t, 51, 200);
        Assert.Equal((1, 1, 0), (t.Civic.Emergency.FiresToday, t.Civic.Emergency.FiresOutToday, t.Civic.Emergency.BurnedToday));
    }

    [Fact]
    public void Fire_IsFoughtByTheEngineThatGetsThereSoonest()
    {
        var t = new Town();
        var home = t.AddHome(70);
        t.Add(BuildingKind.FireStation, 66, size: 2);
        var quick = t.Add(BuildingKind.FireStation, 100, size: 2);
        t.SetDrive(Town.Street(66), 90);
        t.SetDrive(Town.Street(100), 30);
        t.Civic.Emergency.StartFire(Scene);
        t.Civic.Emergency.Minute(0);
        // two engines each: 0 and 1 stand at the slow station
        var trip = Assert.Single(t.Trips);
        Assert.Equal(new TripRequest(new(TripPurpose.Fire, 2), VehicleKinds.FireEngine, Town.Street(100), Town.Street(70), FromLot: quick, ToLot: home), trip);
        Assert.Equal(1, t.Civic.Emergency.FireEnginesOut);

        t.AtMinute(6);
        t.Civic.Emergency.Minute(6);
        Assert.Single(t.Trips); // somebody is on the way
        Assert.True(t.Civic.Emergency.Answers(VehicleKinds.FireEngine, 2));
        Assert.False(t.Civic.Emergency.Answers(VehicleKinds.FireEngine, 0));
        t.Civic.Emergency.Arrived(VehicleKinds.FireEngine, 2, failed: false);
        Assert.False(t.Civic.Emergency.Answers(VehicleKinds.FireEngine, 2));
        Assert.True(Assert.Single(t.Civic.Emergency.Fires).Attended);
        Assert.Equal(6, t.Civic.Emergency.FireResponseToday);

        t.AtMinute(26);
        t.Civic.Emergency.Minute(26);
        Assert.Empty(t.Civic.Emergency.Fires);
        Assert.Equal(1, t.Civic.Emergency.FiresOutToday);
        Assert.Equal((Town.Street(70), Town.Street(100)), (t.Trips[^1].From, t.Trips[^1].To));
        Assert.False(t.Civic.Emergency.Answers(VehicleKinds.FireEngine, 2)); // on its way back
        t.Civic.Emergency.Arrived(VehicleKinds.FireEngine, 2, failed: false);
        Assert.Equal(0, t.Civic.Emergency.FireEnginesOut);
    }

    [Fact]
    public void Engine_WhoseTripFails_IsSentAgainTheNextMinute()
    {
        var t = new Town();
        t.AddHome(70);
        t.Add(BuildingKind.FireStation, 66, size: 2);
        t.Civic.Emergency.StartFire(Scene);
        t.Civic.Emergency.Minute(0);
        t.Civic.Emergency.Arrived(VehicleKinds.FireEngine, 0, failed: true);
        Assert.Equal(0, t.Civic.Emergency.FireEnginesOut);
        t.Civic.Emergency.Minute(1);
        Assert.Equal(2, t.Trips.Count);
    }

    [Fact]
    public void Engine_NextDoor_ArrivesWithinItsOrder_AndGetsHomeWithinTheNext()
    {
        var t = new Town();
        t.AddHome(66, 79, access: Town.Street(66));
        t.Add(BuildingKind.FireStation, 66, size: 2);
        t.OnOrder = order =>
        {
            if (order is ServiceOrder.Go { Trip: var trip }) t.Civic.Emergency.Arrived(trip.Kind, trip.Owner.Id, failed: false);
        };
        t.Civic.Emergency.StartFire(new(66, 79));
        t.Civic.Emergency.Minute(0);
        Assert.True(Assert.Single(t.Civic.Emergency.Fires).Attended);
        Assert.Equal(1, t.Civic.Emergency.FireEnginesOut);
        t.AtMinute(20);
        t.Civic.Emergency.Minute(20);
        Assert.Empty(t.Civic.Emergency.Fires);
        Assert.Equal(0, t.Civic.Emergency.FireEnginesOut);
    }

    [Fact]
    public void Call_IsTreatedByAnAmbulance_OrMissedWithoutOne()
    {
        var t = new Town();
        t.AddHome(70);
        t.Add(BuildingKind.Clinic, 60, size: 2);
        Assert.True(t.Civic.Emergency.StartCall(Scene));
        t.Civic.Emergency.Minute(0);
        var trip = Assert.Single(t.Trips);
        Assert.Equal((TripPurpose.Ambulance, VehicleKinds.Ambulance), (trip.Owner.Purpose, trip.Kind));
        t.AtMinute(4);
        t.Civic.Emergency.Arrived(VehicleKinds.Ambulance, trip.Owner.Id, failed: false);
        Assert.Empty(t.Civic.Emergency.Calls);
        Assert.Equal((1, 1, 0, 4f), (t.Civic.Emergency.CallsToday, t.Civic.Emergency.TreatedToday, t.Civic.Emergency.MissedToday, t.Civic.Emergency.AmbulanceResponseToday));
        t.AtMinute(13);
        t.Civic.Emergency.Minute(13);
        Assert.Single(t.Trips);
        t.AtMinute(14);
        t.Civic.Emergency.Minute(14);
        Assert.Equal(2, t.Trips.Count); // home after ten minutes with the patient

        var alone = new Town();
        alone.AddHome(70);
        alone.Civic.Emergency.StartCall(Scene);
        alone.AtMinute(89);
        alone.Civic.Emergency.Minute(89);
        Assert.Single(alone.Civic.Emergency.Calls);
        alone.AtMinute(90);
        alone.Civic.Emergency.Minute(90);
        Assert.Empty(alone.Civic.Emergency.Calls);
        Assert.Equal((1, 0, 1), (alone.Civic.Emergency.CallsToday, alone.Civic.Emergency.TreatedToday, alone.Civic.Emergency.MissedToday));
    }

    [Fact]
    public void RemovingTheStation_RecallsItsVehicles_AndTheFireBurnsOn()
    {
        var t = new Town();
        t.AddHome(70);
        var station = t.Add(BuildingKind.FireStation, 66, size: 2);
        t.Civic.Emergency.StartFire(Scene);
        t.Civic.Emergency.Minute(0);
        t.Civic.Emergency.Arrived(VehicleKinds.FireEngine, 0, failed: false);
        t.Remove(station);
        t.Civic.Emergency.Recall(station);
        Assert.Equal(2, Assert.IsType<ServiceOrder.Recall>(t.Orders[^1]).Owners.Count);
        Assert.Equal(0, t.Civic.Emergency.FireEnginesOut);
        Assert.False(Assert.Single(t.Civic.Emergency.Fires).Attended);
    }

    [Fact]
    public void ResponseMinutes_AreDrivenAlongTheStreet()
    {
        var t = new Town();
        t.AddHome(70);
        t.Add(BuildingKind.FireStation, 60, size: 2);
        t.LookOver();
        // ten seconds a cell on the road are a minute on the clock
        Assert.Equal(10, t.Civic.Emergency.FireMinutesAt(Scene), 4);
        Assert.Equal(10, t.Civic.Emergency.FireMinutesAt(new(70, 80)), 4);
        Assert.Equal(12, t.Civic.Emergency.FireMinutesAt(new(72, 79)), 4); // open land beside the street
        Assert.Equal(float.PositiveInfinity, t.Civic.Emergency.FireMinutesAt(new(70, 90)));
        Assert.Equal(float.PositiveInfinity, t.Civic.Emergency.AmbulanceMinutesAt(Scene));
    }

    [Fact]
    public void ADerelictBuilding_CatchesFireToo_AnEmptyOneDoesNot()
    {
        var t = new Town { People = new(5_000, 5_000, 0, 0) };
        var house = t.Houses[t.AddHome(70, occupants: 0)]!;
        void Dice()
        {
            t.LookOver();
            t.Emergencies.Doubles.Clear();
            foreach (var d in new[] { 0, 0.5, 0.999 }) t.Emergencies.Doubles.Enqueue(d);
            t.Civic.Emergency.Minute(1);
        }
        Dice();
        Assert.Empty(t.Civic.Emergency.Fires);
        house.Abandoned = true;
        Dice();
        Assert.Equal(Scene, Assert.Single(t.Civic.Emergency.Fires).Cell);
    }
}
