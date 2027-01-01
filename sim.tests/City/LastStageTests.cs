namespace OpenCity.Sim.Tests.City;

/// <summary>The choice at the last stage: the metro, all of it, or a highway of the city's own.</summary>
public class LastStageTests
{
    private const int East = Grid.Size - 1;
    private static readonly int Y = MallTown.Y;
    private static readonly Int2 Edge = new(East, 40), End = new(130, 40);

    private static SimWorld Land(bool earned = true)
    {
        var w = SimWorld.CreateNew(7);
        Array.Clear(w.Water);
        w.FreeMetroForTests(false);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(120, Y), 4);
        if (earned) w.Milestones.Reached[3] = 30;
        return w;
    }

    private static SimWorld Reload(SimWorld w)
    {
        var again = SimWorld.Restore(SaveGame.Capture(w));
        again.FreeMetroForTests(false);
        return again;
    }

    private static readonly Int2 A = new(40, Y + 1), B = new(60, Y + 1);

    // ---- the metro ----

    [Fact]
    public void NothingOfTheMetroIsBuilt_BeforeItIsChosen()
    {
        var w = Land(earned: false);
        var money = w.Budget.Money;
        void Nothing()
        {
            Assert.False(w.MetroOpen);
            Assert.False(w.PlaceStation(A));
            Assert.False(w.PlaceUtility(A, BuildingKind.MetroStation));
            Assert.False(w.PlaceUtility(new(East, 60), BuildingKind.MetroPortal));
            Assert.False(w.CanPlacePortal(new(East, 60)));
            Assert.False(w.LinkStation(A, -1));
            Assert.False(w.CreateMetroLine([new(0, 60), new(East, 60)], false));
            Assert.Equal(money, w.Budget.Money);
            Assert.DoesNotContain(w.Buildings, b => b is not null);
        }
        Nothing();
        Assert.False(w.MayChooseLast);
        Assert.False(w.ChooseMetro());
        w.Milestones.Reached[3] = 30;
        Assert.True(w.MayChooseLast);
        Nothing();
    }

    [Fact]
    public void ItsPriceIsThereToBuildItWith_AndThenItIsPaidAsEver()
    {
        var w = Land();
        var money = w.Budget.Money;
        Assert.True(w.ChooseMetro());
        Assert.Equal((money - 1_000_000, 1_000_000L), (w.Budget.Money, w.MetroCredit));
        Assert.False(w.MayChooseLast);
        Assert.False(w.ChooseMetro());
        money = w.Budget.Money;
        Assert.True(w.PlaceStation(A) && w.PlaceStation(B));
        var line = w.QuoteMetroLine([A, B], false);
        Assert.True(w.CreateMetroLine([A, B], false));
        Assert.Equal((money, 1_000_000 - 2 * MetroNetwork.StationCost - line), (w.Budget.Money, w.MetroCredit));

        w = Reload(w);
        Assert.True(w.MetroOpen);
        Assert.Equal(1_000_000 - 2 * MetroNetwork.StationCost - line, w.MetroCredit);
        for (var x = 24; w.MetroCredit >= MetroNetwork.StationCost; x++) Assert.True(w.PlaceStation(new(x, Y - 1)));
        var left = w.MetroCredit;
        money = w.Budget.Money;
        Assert.Equal(MetroNetwork.StationCost - left, w.MetroBill(MetroNetwork.StationCost));
        Assert.True(w.PlaceStation(new(110, Y - 1)));
        Assert.Equal((money - (MetroNetwork.StationCost - left), 0L), (w.Budget.Money, w.MetroCredit));
        Assert.True(w.PlaceStation(new(112, Y - 1)));
        Assert.Equal(money - (2 * MetroNetwork.StationCost - left), w.Budget.Money);
    }

    [Fact]
    public void WithoutTheMoneyForTheRest_NothingIsBuilt_AndTheCreditStays()
    {
        var w = Land();
        w.ChooseMetro();
        for (var x = 24; w.MetroCredit >= MetroNetwork.StationCost; x++) w.PlaceStation(new(x, Y - 1));
        var (left, count) = (w.MetroCredit, w.Buildings.Count);
        Assert.InRange(left, 0, MetroNetwork.StationCost - 1);
        w.Budget.Money = MetroNetwork.StationCost - left - 1;
        Assert.False(w.PlaceStation(new(110, Y - 1)));
        Assert.Equal((left, count), (w.MetroCredit, w.Buildings.Count));
    }

    [Fact]
    public void TrainsBoughtOnCredit_DoNotTurnIntoCash()
    {
        var w = Land();
        w.ChooseMetro();
        w.PlaceStation(A);
        w.PlaceStation(B);
        w.CreateMetroLine([A, B], false);
        var id = w.Metro.Lines[0].Id;
        var (money, credit) = (w.Budget.Money, w.MetroCredit);
        for (var i = 0; i < 5; i++)
        {
            w.Obey(new SetMetroTrains(id, 8));
            w = Reload(w);
            w.Obey(new SetMetroTrains(id = w.Metro.Lines[0].Id, 1));
        }
        Assert.Equal(money, w.Budget.Money);
        Assert.Equal(credit - 5 * 7 * MetroNetwork.TrainCost + MetroNetwork.TrainCost + (5 * 7) * MetroNetwork.TrainResale, w.MetroCredit);

        // nor does taking the sale back again and again make credit
        credit = w.MetroCredit;
        w.Obey(new SetMetroTrains(id, 8));
        for (var i = 0; i < 3; i++)
        {
            w.Obey(new SetMetroTrains(id, 1));
            w.Obey(new Undo());
        }
        Assert.Equal((money, credit - 7 * MetroNetwork.TrainCost, 8), (w.Budget.Money, w.MetroCredit, w.Metro.Lines[0].Trains));
        w.Obey(new SetMetroTrains(id, 1));
        Assert.Equal(money, w.Budget.Money);
    }

    [Fact]
    public void TrainsBoughtInCash_AreSoldForCash()
    {
        var w = Land();
        w.ChooseMetro();
        w.PlaceStation(A);
        w.PlaceStation(B);
        w.CreateMetroLine([A, B], false);
        for (var x = 24; w.MetroCredit >= MetroNetwork.StationCost; x++) w.PlaceStation(new(x, Y - 1));
        var id = w.Metro.Lines[0].Id;
        w.SetMetroTrains(id, 2 + (int)(w.MetroCredit / MetroNetwork.TrainCost));
        w.PlaceStation(new(110, Y - 1));
        Assert.Equal(0, w.MetroCredit);
        var (money, had) = (w.Budget.Money, w.Metro.Lines[0].Trains);
        w.SetMetroTrains(id, 8);
        Assert.Equal(money - (8 - had) * MetroNetwork.TrainCost, w.Budget.Money);
        w.SetMetroTrains(id, 1);
        // as many as were bought with the credit go back to it, the others are cash
        Assert.Equal(7 * MetroNetwork.TrainResale, w.MetroCredit + w.Budget.Money - (money - (8 - had) * MetroNetwork.TrainCost));
        Assert.Equal(had * MetroNetwork.TrainResale, w.MetroCredit);
    }

    [Fact]
    public void AnOldCityWithAMetro_HasChosenIt()
    {
        var w = Land(earned: false);
        w.FreeMetroForTests(true);
        w.PlaceStation(A);
        w.PlaceStation(B);
        w.CreateMetroLine([A, B], false);
        var save = SaveGame.Capture(w);
        save.MetroChosen = null;
        var old = SimWorld.Restore(save);
        old.FreeMetroForTests(false);
        Assert.True(old.MetroChosen && old.MetroOpen);
        Assert.Equal(0, old.MetroCredit);
        Assert.Single(old.Metro.Lines);
        old.Milestones.Reached[3] = 30;
        Assert.False(old.MayChooseLast);
        Assert.True(old.PlaceStation(new(80, Y + 1)));
    }

    // ---- the highway ----

    [Fact]
    public void AHighwayLeadsOutside_AndNeverGoes_AndThereIsNoMetroAfterIt()
    {
        var w = Land();
        w.PlaceRoad(new(120, Y), new(120, 40), 4);
        w.PlaceRoad(new(120, 40), new(129, 40), 4);
        Assert.Equal(Obstacle.None, w.WhyNoHighway(Edge, End));
        Assert.True(w.HighwayLeadsOn(Edge, End));
        var money = w.Budget.Money;
        w.Obey(new PlaceRoad(new(20, 20), new(30, 20), 2));
        w.Obey(new PlaceHighway(Edge, End));
        Assert.Equal(money - 1_000_000 - w.QuoteRoad(new(20, 22), new(30, 22), 2), w.Budget.Money);
        Assert.Null(w.UndoCells);
        Assert.Equal([w.OutsideCell, w.OutsideCell2, Grid.Index(Edge)], w.Gates);
        Assert.Equal(Grid.Index(Edge), w.GateFor(Grid.Index(120, 60), 0, inbound: true));
        Assert.All(Enumerable.Range(130, 30), x => Assert.True(w.Roads.Highway[Grid.Index(x, 40)] && w.Roads.Lanes[Grid.Index(x, 40)] == 6));

        Assert.False(w.MayChooseLast);
        Assert.False(w.ChooseMetro());
        Assert.False(w.MetroOpen);
        Assert.False(w.PlaceHighway(new(East, 100), new(130, 100)));
        w.Bulldoze(new(125, 35), new(East, 45));
        w.PaintZone(new(125, 35), new(East, 45), ZoneType.Residential);
        Assert.All(Enumerable.Range(130, 30), x => Assert.True(w.Roads.Highway[Grid.Index(x, 40)]));

        w = Reload(w);
        Assert.Equal([w.OutsideCell, w.OutsideCell2, Grid.Index(Edge)], w.Gates);
        Assert.False(w.MayChooseLast);
        Assert.False(w.MetroOpen);
    }

    [Fact]
    public void ItCostsTheSameEveryDay()
    {
        long Day(bool highway)
        {
            var w = Land();
            if (highway) Assert.True(w.PlaceHighway(Edge, End));
            w.Clock.Tick = SimClock.TicksPerDay - 1;
            w.Step();
            return w.Budget.LastExpense;
        }
        Assert.Equal(6_000, Day(true) - Day(false));
    }

    [Theory]
    [InlineData(159, 40, 141, 40, Obstacle.TooShort)]
    [InlineData(159, 40, 140, 40, Obstacle.None)]
    [InlineData(150, 40, 120, 40, Obstacle.FromEdge)]
    [InlineData(159, 40, 130, 41, Obstacle.FromEdge)]
    [InlineData(159, 40, 159, 80, Obstacle.FromEdge)]
    [InlineData(159, 159, 159, 120, Obstacle.FromEdge)]
    [InlineData(60, 0, 60, 159, Obstacle.FromEdge)]
    [InlineData(60, 0, 60, 30, Obstacle.None)]
    [InlineData(60, 159, 60, 130, Obstacle.None)]
    [InlineData(0, 40, 30, 40, Obstacle.Highway)]
    [InlineData(11, 0, 11, 30, Obstacle.Highway)]
    [InlineData(159, 40, 11, 40, Obstacle.Highway)]
    [InlineData(159, 40, 12, 40, Obstacle.None)]
    public void WhereItMayRun(int x0, int y0, int x1, int y1, Obstacle why) => Assert.Equal(why, Land().WhyNoHighway(new(x0, y0), new(x1, y1)));

    [Fact]
    public void WhateverIsInItsWay_SaysSo()
    {
        Obstacle After(Action<SimWorld> build)
        {
            var w = Land();
            build(w);
            var why = w.WhyNoHighway(Edge, End);
            Assert.Equal(why == Obstacle.None, w.PlaceHighway(Edge, End));
            return why;
        }
        Assert.Equal(Obstacle.Building, After(w => w.PlaceUtility(new(140, 40), BuildingKind.SmallPark)));
        Assert.Equal(Obstacle.Deck, After(w => w.PlaceDeck(new(140, 30), new(140, 50), 4)));
        Assert.Equal(Obstacle.AlongStreet, After(w => w.PlaceRoad(new(135, 40), new(145, 40), 2)));
        Assert.Equal(Obstacle.AlongStreet, After(w => w.PlaceRoad(new(135, 41), new(145, 41), 2)));
        Assert.Equal(Obstacle.AlongStreet, After(w => w.PlaceRoad(new(135, 39), new(145, 39), 2)));
        Assert.Equal(Obstacle.None, After(w => w.PlaceRoad(new(135, 38), new(145, 38), 2)));
        Assert.Equal(Obstacle.Walkway, After(w => w.PlaceWalkway(new(140, 30), new(140, 50))));
        Assert.Equal(Obstacle.None, After(w => w.PlaceRoad(new(140, 30), new(140, 50), 2)));
        Assert.Equal(Obstacle.BusStop, After(w =>
        {
            w.PlaceRoad(new(140, 30), new(140, 50), 2);
            Assert.True(w.ToggleBusStop(new(140, 40)));
        }));
    }

    [Fact]
    public void NoStreetIsLaidAlongIt_OnlyAcrossAndPastItsEnd()
    {
        var w = Land();
        Assert.True(w.PlaceHighway(Edge, End));
        foreach (var y in new[] { 39, 41 }) Assert.Equal(Obstacle.AlongHighway, w.WhyNoRoad(new(135, y), new(145, y), 2));
        Assert.Equal(Obstacle.None, w.WhyNoRoad(new(135, 42), new(145, 42), 2));
        Assert.Equal(Obstacle.None, w.WhyNoRoad(new(140, 30), new(140, 50), 2));
        // past the end, and on from it
        Assert.Equal(Obstacle.None, w.WhyNoRoad(new(129, 30), new(129, 50), 2));
        Assert.Equal(Obstacle.None, w.WhyNoRoad(new(120, 40), new(129, 40), 2));
    }

    [Fact]
    public void ItBridgesTheRiver_ClearsHomes_AndMeetsStreetsWithLights()
    {
        var w = Land();
        for (var y = 0; y < Grid.Size; y++) w.Water[Grid.Index(150, y)] = true;
        w.PlaceRoad(new(140, 30), new(140, 50), 2);
        for (var y = 30; y <= 50; y++) w.ToggleOneWay(new(140, y));
        w.PlaceRoad(new(135, 30), new(135, 39), 2);
        w.PaintBusLane(new(140, 30), new(140, 50), true);
        MallTown.Grow(w, new(141, 40), ZoneType.Residential, 2);
        Assert.Equal(1_000_000 + Specs.BulldozeCost, w.QuoteHighway(Edge, End));
        Assert.Single(w.DisplacedByHighway(Edge, End));
        Assert.Equal([new Int2(140, 40)], w.CrossedByHighway(Edge, End));
        Assert.True(w.PlaceHighway(Edge, End));
        Assert.Null(w.BuildingOn(new Int2(141, 40)));
        Assert.True(w.Roads.Highway[Grid.Index(150, 40)]);
        Assert.True(w.Roads.HasLights(Grid.Index(140, 40)));
        Assert.True(w.Roads.HasLights(Grid.Index(135, 40)));
        Assert.Equal((-1, false), (w.Roads.OneWay[Grid.Index(140, 40)], w.Roads.BusLane[Grid.Index(140, 40)]));
    }

    [Fact]
    public void AnInterchangeTakesThePlaceOfItsLights()
    {
        var w = Land();
        w.PlaceRoad(new(140, 20), new(140, 60), 4);
        Assert.True(w.PlaceHighway(Edge, new(110, 40)));
        Assert.Contains(new Int2(140, 40), w.InterchangeSites(InterchangeKind.Diamond, across: true));
        Assert.True(w.PlaceInterchange(new(140, 40), InterchangeKind.Diamond, across: true));
    }

    [Fact]
    public void WithoutTheMoneyOrTheStage_ThereIsNone()
    {
        var w = Land(earned: false);
        Assert.False(w.PlaceHighway(Edge, End));
        w.Milestones.Reached[3] = 30;
        w.Budget.Money = 999_999;
        Assert.False(w.PlaceHighway(Edge, End));
        Assert.False(w.ChooseMetro());
        Assert.False(w.HasOwnHighway || w.MetroChosen);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceHighway(Edge, End));
        Assert.Equal(0, w.Budget.Money);
    }

    /// <summary>Works in the far east that only the new highway joins to the outside.</summary>
    [Fact]
    public void StaffAndGoodsComeAndGoByIt()
    {
        var w = Land();
        const int y = 40;
        w.PlaceRoad(new(100, y), new(129, y), 4);
        Assert.True(w.PlaceHighway(new(East, y), new(130, y)));
        foreach (var (x, kind) in new[] { (102, BuildingKind.PowerPlant), (104, BuildingKind.WaterPump), (106, BuildingKind.SewagePlant), (108, BuildingKind.GarbageDump) }) Assert.True(w.PlaceUtility(new(x, y + 1), kind));
        w.PaintZone(new(111, y - 1), new(127, y - 1), ZoneType.Industrial);
        var gate = Grid.Index(East, y);
        bool came = false, went = false;
        var flows = new List<(int origin, int dest)>();
        for (var i = 0; i < 72000 * 3 / 2; i++)
        {
            w.Step();
            if (i % 20 != 0) continue;
            w.Traffic.FlowsThrough(gate, flows);
            came |= flows.Any(f => f.origin == gate);
            went |= flows.Any(f => f.dest == gate);
        }
        Assert.True(w.ExternalWorkers > 30, $"outsiders={w.ExternalWorkers}");
        Assert.True(came && went, $"came={came} went={went}");
    }
}
