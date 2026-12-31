namespace OpenCity.Sim.Tests.City;

/// <summary>The landmark a city chooses once and for good, what happy people are worth, and the fairs.</summary>
public class SignatureTests
{
    private static readonly int Y = MallTown.Y;
    private const BuildingKind Park = BuildingKind.CentralPark, Hall = BuildingKind.ConventionCenter;

    private static SimWorld Town(int homes = 8, int factories = 4)
    {
        var w = MallTown.Create(homes, factories);
        w.Milestones.Reached[1] = 20;
        w.Events.Clear();
        return w;
    }

    private static SimWorld Reload(SimWorld w) => SimWorld.Restore(SaveGame.Capture(w));

    /// <summary>A hall at the east edge of the map, right by a way in of its own.</summary>
    private static SimWorld FairTown(int homes = 8)
    {
        var w = Town(homes);
        w.OpenEdgeForTests(new(120, Y), new(Grid.Size - 1, Y), 6);
        Assert.True(w.PlaceUtility(new(Grid.Size - 7, Y + 1), Hall));
        Assert.True(w.FairMinutes < 22, $"{w.FairMinutes} minutes");
        return w;
    }

    private static void Midnight(SimWorld w)
    {
        w.Clock.Tick = (w.Clock.Day + 1L) * SimClock.TicksPerDay - 1;
        w.Step();
    }

    // ---- one of the two, once ----

    [Theory]
    [InlineData(Park, Hall)]
    [InlineData(Hall, Park)]
    public void OpensWithTheSecondStage_AndTheOtherIsGoneForGood(BuildingKind chosen, BuildingKind other)
    {
        var w = Town();
        w.Milestones.Reached[1] = 0;
        Assert.False(w.MayChooseSignature);
        Assert.False(w.PlaceUtility(new(50, Y + 1), chosen));
        w.Milestones.Reached[1] = 20;
        Assert.True(w.MayChooseSignature);

        var money = w.Budget.Money;
        Assert.True(w.PlaceUtility(new(50, Y + 1), chosen));
        Assert.Equal(money - 500_000, w.Budget.Money);
        Assert.False(w.MayChooseSignature);
        Assert.False(w.PlaceUtility(new(56, Y + 1), other));
        Assert.False(w.PlaceUtility(new(56, Y + 1), chosen));

        w = Reload(w);
        Assert.Equal(chosen, w.Signature?.Kind);
        Assert.False(w.PlaceUtility(new(56, Y + 1), other));
    }

    [Theory]
    [InlineData(Park)]
    [InlineData(Hall)]
    public void NothingGetsRidOfIt_ButItMoves(BuildingKind kind)
    {
        var w = Town();
        w.Obey(new PlaceRoad(new(48, Y + 8), new(56, Y + 8), 2));
        Assert.True(w.UndoCells is not null);
        w.Obey(new PlaceUtility(new(50, Y + 1), kind));
        var id = w.Signature!.Id;
        Assert.False(w.UndoCells is not null);
        w.Obey(new Undo());
        Assert.Equal(id, w.Signature?.Id);

        Assert.False(w.Bulldoze(new(51, Y + 2), new(51, Y + 2), byHand: true));
        w.Bulldoze(new(49, Y + 1), new(57, Y + 8));
        w.PaintZone(new(49, Y + 1), new(57, Y + 6), ZoneType.Residential);
        w.PlaceRoad(new(52, Y), new(52, Y + 9), 4);
        w.PlaceDeck(new(47, Y + 2), new(60, Y + 2), 4);
        Assert.Equal(id, w.Signature?.Id);
        Assert.All(Enumerable.Range(0, Specs.Size(kind)), i => Assert.Equal(id, w.BuildingOn(new(50 + i, Y + 1 + i))?.Id));

        var money = w.Budget.Money;
        w.Obey(new MoveBuilding(id, new(50, Y - Specs.Size(kind))));
        Assert.Equal(money - 100_000, w.Budget.Money);
        Assert.Equal(new Int2(50, Y - Specs.Size(kind)), w.Signature!.Cell);
        w.Obey(new Undo());
        Assert.Equal(new Int2(50, Y + 1), w.Signature!.Cell);
    }

    [Fact]
    public void TheHallNeedsAStreet_TheParkDoesNot()
    {
        var w = Town();
        Assert.Equal(Obstacle.None, w.WhyNoLot(new(50, Y + 20), Park));
        Assert.NotEqual(Obstacle.None, w.WhyNoLot(new(50, Y + 20), Hall));
        Assert.Equal(3_000, Specs.UtilityUpkeep(Park, 14.4));
        Assert.Equal(3_000, Specs.UtilityUpkeep(Hall, 14.4));
    }

    // ---- what happiness is worth ----

    [Fact]
    public void AHappyHome_GrowsWithoutCrowds_AndNothingElseIsWaived()
    {
        var w = Town();
        var home = MallTown.Grow(w, new(50, Y - 1), ZoneType.Residential, 2);
        w.LowDensity[Grid.Index(home.Cell)] = false;
        Assert.True(w.BustleAt(home.Cell) < 500);
        (home.Happiness.Value) = 0.8999f;
        var needs = w.UpgradeNeeds(home);
        Assert.True(needs.HasFlag(UpgradeNeed.Bustle));
        home.Happiness.Value = 0.9f;
        Assert.Equal(needs & ~UpgradeNeed.Bustle, w.UpgradeNeeds(home));
        Assert.NotEqual(UpgradeNeed.None, w.UpgradeNeeds(home)); // nobody lives there yet
        w.Tuning.HappyEnough = 2;
        Assert.Equal(needs, w.UpgradeNeeds(home));
        w.Tuning.HappyEnough = Happiness.GrowsFrom;
        home.Happiness.Value = -1; // not known yet
        Assert.Equal(needs, w.UpgradeNeeds(home));

        var firm = MallTown.Grow(w, new(52, Y - 1), ZoneType.Industrial, 2);
        firm.Happiness.Value = 1;
        Assert.True(w.UpgradeNeeds(firm).HasFlag(UpgradeNeed.Bustle));
    }

    [Fact]
    public void TheParkMakesItsNeighboursHappier_AsLongAsItIsOpen()
    {
        var w = Town();
        // the park covers rows 1 to 5 below the street and columns 46 to 50; eight steps to the left is 38
        Assert.True(w.PlaceUtility(new(46, Y + 1), Park));
        Building near = MallTown.Grow(w, new(38, Y + 1), ZoneType.Residential, 2), far = MallTown.Grow(w, new(37, Y + 1), ZoneType.Residential, 2);
        Assert.True(w.LivesByCentralPark(near));
        Assert.False(w.LivesByCentralPark(far));
        foreach (var b in new[] { near, far }) b.Occupants = 10;

        w.CloseHappinessForTests(near, open: true);
        w.CloseHappinessForTests(far, open: true);
        Assert.Equal(Math.Min(1, far.Happiness.Value + 0.15f), near.Happiness.Value, 3);
        Assert.True(far.Happiness.Value <= 0.85f, "there has to be room for the bonus");
        w.CloseHappinessForTests(near, open: false);
        Assert.Equal(far.Happiness.Value, near.Happiness.Value, 3);

        w.Signature!.Powered = false;
        Assert.False(w.LivesByCentralPark(near));
    }

    [Fact]
    public void ThePreview_ListsTheHomesThatOnlyTheParkWouldLift()
    {
        var w = Town();
        Building Home(int x, float happy)
        {
            var b = MallTown.Grow(w, new(x, Y - 1), ZoneType.Residential, 2);
            b.Happiness.Value = happy;
            return b;
        }
        var lifted = Home(50, 0.75f);
        Home(51, 0.74f);
        Home(52, 0.9f);
        Home(63, 0.8f); // nine steps from a park that ends at 54
        Assert.Equal([lifted.Id], w.LiftedByPark(new(50, Y + 1)).Where(b => b.Cell.X >= 50).Select(b => b.Id));
    }

    // ---- fairs ----

    [Theory]
    [InlineData(18, 4_000)]
    [InlineData(31.5f, 2_000)]
    [InlineData(45, 0)]
    [InlineData(float.PositiveInfinity, 0)]
    public void FewerCome_TheLongerItTakes(float minutes, int people) => Assert.Equal(people, SimWorld.FairVisitors(minutes));

    [Fact]
    public void AFair_FillsUp_Pays_SurvivesASave_AndLeavesNobodyBehind()
    {
        var w = FairTown();
        while (!EventSpecs.IsFairDay(w.Clock.Day + 1)) Midnight(w);
        Midnight(w);
        var all = SimWorld.FairVisitors(w.FairMinutes);
        Assert.InRange(all, 3_000, 4_000);
        Assert.Equal((all, 0), (w.Fair.Planned, w.Fair.Admitted));

        w.RunTo(w.Clock.Day, 10);
        Assert.InRange(w.Fair.Admitted, 500, all - 100);
        var at = (w.Fair.Planned, w.Fair.Admitted, w.Fair.Income);
        var r = Reload(w);
        Assert.Equal(at, (r.Fair.Planned, r.Fair.Admitted, r.Fair.Income));
        Assert.Equal(w.FairMinutes, r.FairMinutes);

        w.RunTo(w.Clock.Day, 12);
        Assert.Equal((all, all * 12L), (w.Fair.Admitted, w.Fair.Income));
        var day = w.Clock.Day;
        w.RunTo(day, 23);
        var cars = new List<VehicleView>();
        w.SnapshotVehicles(cars);
        Assert.DoesNotContain(cars, c => c.Kind == SimWorld.KindVisitor);
        while (w.Clock.Day == day) w.Step();
        Assert.Equal(new FairDay(day, all, all, all * 12L), w.LastFair);
        Assert.Equal(all * 12L, w.Budget.LastFairs);
        Assert.Equal(w.Budget.LastIncome - w.Budget.LastExpense, w.Milestones.Week[^1].Net);
        r = Reload(w);
        Assert.Equal((w.LastFair, all * 12L), (r.LastFair, r.Budget.LastFairs));
    }

    [Fact]
    public void FairsAreHeld_OnTuesdayToThursday_WhileTheLightsAreOn()
    {
        var w = FairTown();
        for (var i = 0; i < 9; i++)
        {
            Midnight(w);
            Assert.Equal(w.Clock.Day % 7 is >= 1 and <= 3, w.Fair.Running is not null);
        }
        while (!EventSpecs.IsFairDay(w.Clock.Day + 1)) Midnight(w);
        foreach (var pump in w.Buildings.Where(b => b is { Kind: BuildingKind.WaterPump }).Select(b => b!.Cell).ToList()) w.Bulldoze(pump, pump);
        Assert.False(w.Signature!.HasUtilities);
        Midnight(w);
        Assert.Null(w.Fair.Running);
    }

    [Fact]
    public void WhenTheWaterIsCut_NobodyElseGetsIn_OrPays()
    {
        var w = FairTown();
        while (!EventSpecs.IsFairDay(w.Clock.Day + 1)) Midnight(w);
        Midnight(w);
        // the water is cut while most are yet to come: whoever gets there from now on turns round
        w.RunTo(w.Clock.Day, 9);
        foreach (var pump in w.Buildings.Where(b => b is { Kind: BuildingKind.WaterPump }).Select(b => b!.Cell).ToList()) w.Bulldoze(pump, pump);
        w.Run(SimClock.TicksPerGameMinute);
        var got = w.Fair.Admitted;
        Assert.True(got < 1_500);
        w.RunTo(w.Clock.Day, 13);
        Assert.Equal((got, got * 12L), (w.Fair.Admitted, w.Fair.Income));
    }

    [Fact]
    public void AFairAndAnEvent_KeepOutOfEachOthersWay()
    {
        var w = FairTown(homes: 16);
        while (!EventSpecs.IsFairDay(w.Clock.Day + 1)) Midnight(w);
        w.Bookings.Book(new(EventKind.Election, EventSize.Small, -1, w.Clock.Day + 1));
        Assert.True(w.PlaceUtility(new(40, Y + 1), BuildingKind.ElementarySchool));
        Midnight(w);
        w.RunTo(w.Clock.Day, 17);
        Assert.True(w.Crowd.Admitted <= w.Crowd.Planned);
        Assert.True(w.Fair.Planned > 3_000);
        Assert.Equal((w.Fair.Planned, w.Fair.Planned * 12L), (w.Fair.Admitted, w.Fair.Income));
        Assert.Equal(w.Crowd.Admitted * 2L, w.Crowd.Income);
    }
}
