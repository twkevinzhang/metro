namespace OpenCity.Sim.Tests.City;

/// <summary>Shoppers from outside the map in a whole city.</summary>
public class OutsideShopperTests
{
    private const int Day = MallTown.Day;
    private static readonly int Y = MallTown.Y;

    /// <summary>A mall by itself on a street from the highway, and nobody living in the city.</summary>
    private static (SimWorld W, Building Mall) Town(bool terminal = false, bool parking = true, int at = 80)
    {
        var w = SimWorld.CreateNew(7);
        Array.Clear(w.Water);
        w.RequireParking(parking);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(120, Y), 4);
        foreach (var (x, kind) in new[] { (100, BuildingKind.PowerPlant), (102, BuildingKind.WaterPump), (104, BuildingKind.SewagePlant) })
            Assert.True(w.PlaceUtility(new(x, Y + 1), kind));
        var mall = MallTown.Grow(w, new(at, Y - 1), ZoneType.Commercial, 3);
        if (terminal) Assert.True(w.PlaceUtility(new(at + 2, Y + 1), BuildingKind.CoachTerminal));
        for (var i = 0; i < 4; i++) w.NewResident(Residents.Outside, mall.Id);
        return (w, mall);
    }

    private static int Came(Building mall) => mall.MallState.OutsideBy.Sum();
    private static int CameYesterday(Building mall) => mall.MallState.OutsideByYesterday.Sum();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheyComeFromTheSecondDayOn_BuySomething_AndLeave(bool leaping)
    {
        var (w, mall) = Town(terminal: true);
        if (leaping) w.BeginLeap();
        w.RunTo(1, 0);
        Assert.Equal(0, CameYesterday(mall));
        w.RunTo(1, 6);
        Assert.InRange(mall.MallState.OutsidePlanned, 20, 100);
        w.RunTo(2, 0);
        w.Step();
        Assert.InRange(CameYesterday(mall), mall.MallState.OutsidePlanned / 2, 100);
        Assert.Equal(CameYesterday(mall) * CommerceSpecs.OutsiderPays, w.Budget.LastOutsideTrade);
        Assert.Equal((0, 0), (mall.ArrivedByYesterday.Sum(), w.Population));
        Assert.Equal(CameYesterday(mall), mall.RecentCustomers[0]);
        w.RunTo(2, 5);
        Assert.Equal(0, w.Outsiders.Count);
        Assert.Equal(0, w.ParkingOf(mall.Id).Taken);
    }

    [Fact]
    public void ByATerminalTheyComeByCoach_WithoutItByCar()
    {
        var (w, mall) = Town(terminal: true);
        w.BeginLeap();
        w.RunTo(2, 0);
        w.Step();
        Assert.True(mall.MallState.OutsideByYesterday[(int)ShopMode.Bus] > 0, string.Join('/', mall.MallState.OutsideByYesterday));
        var terminal = w.Buildings.First(b => b is { Kind: BuildingKind.CoachTerminal })!;
        Assert.True(w.CoachesOf(terminal.Id)!.Value.RidersYesterday >= mall.MallState.OutsideByYesterday[(int)ShopMode.Bus]);
        w.RunTo(2, 5);
        w.Bulldoze(terminal.Cell, terminal.Cell);
        w.RunTo(3, 0);
        w.Step();
        Assert.Equal(0, mall.MallState.OutsideByYesterday[(int)ShopMode.Bus]);
        Assert.True(mall.MallState.OutsideByYesterday[(int)ShopMode.Car] > 0);
    }

    [Fact]
    public void WithNothingToBuyTheyPayNothing()
    {
        var (w, mall) = Town();
        w.BeginLeap();
        w.RunTo(1, 6);
        while (w.Clock.Day < 2)
        {
            mall.Stock = 0;
            w.Step();
        }
        Assert.Equal((0, 0L), (CameYesterday(mall), w.Budget.LastOutsideTrade));
        Assert.True(mall.EmptyYesterday > 0);
    }

    [Fact]
    public void WithoutASpaceOrARide_TheyStayAway()
    {
        var (w, mall) = Town();
        w.BeginLeap();
        w.RunTo(1, 6);
        Assert.True(mall.MallState.OutsidePlanned > 0);
        while (w.Parks.Take(mall.Id, staff: false) >= 0) { }
        w.RunTo(1, 23);
        Assert.Equal((0, 0), (Came(mall), w.Outsiders.Count));
        w.RunTo(2, 6);
        Assert.Equal(0, mall.MallState.OutsidePlanned);
    }

    [Fact]
    public void WhenTheTerminalGoesWhileTheyAreInside_TheyStillGetHome()
    {
        var (w, mall) = Town(terminal: true);
        Assert.True(w.RunUntil(() => mall.MallState.OutsideBy[(int)ShopMode.Bus] > 3, 2 * Day));
        var terminal = w.Buildings.First(b => b is { Kind: BuildingKind.CoachTerminal })!;
        w.Bulldoze(terminal.Cell, terminal.Cell);
        w.RunTo(2, 5);
        Assert.Equal(0, w.Outsiders.Count);
    }

    [Fact]
    public void WhenTheMallGoes_NobodyIsLeftBehind()
    {
        var (w, mall) = Town(terminal: true);
        Assert.True(w.RunUntil(() => Came(mall) > 3, 2 * Day));
        w.Bulldoze(mall.Cell, mall.Cell);
        w.RunTo(2, 5);
        Assert.Equal(0, w.Outsiders.Count);
    }

    [Fact]
    public void ALosingTerminalWithFewMallsByIt_IsPointedOut()
    {
        var (w, mall) = Town(terminal: true);
        var line = w.Buses.Coaches[0];
        Assert.Equal([mall], w.MallsByCoachStop(line.Stops[0]));
        line.BalanceYesterday = 1000;
        Assert.NotEqual(AdviceFact.NoMalls, w.AdviceFrom(Adviser.Bus).Fact);
        line.BalanceYesterday = -240;
        // on its first day there is no yesterday to speak of
        Assert.NotEqual(AdviceFact.NoMalls, w.AdviceFrom(Adviser.Bus).Fact);
        w.Buildings[line.Terminal]!.OpenedDay = -2;
        Assert.Equal(new Advice(AdviceGrade.Trouble, AdviceFact.NoMalls, 240 + Specs.CoachTerminalUpkeep), w.AdviceFrom(Adviser.Bus));
        foreach (var x in new[] { 78, 79 }) MallTown.Grow(w, new(x, Y - 1), ZoneType.Commercial, 3);
        Assert.NotEqual(AdviceFact.NoMalls, w.AdviceFrom(Adviser.Bus).Fact);
    }

    [Fact]
    public void TheMapOfAMallShowsWhereTheyComeIn()
    {
        var (w, mall) = Town();
        w.BeginLeap();
        w.RunTo(1, 20);
        var trips = w.LastTripsOf(mall, TripView.Customers);
        Assert.True(trips.Outside > 0);
        Assert.Contains(trips.Ways(TripView.Customers).Stretches, s => Math.Min(s.A.X, s.B.X) < SimWorld.StreetEndX * Grid.CellMeters);
    }

    [Fact]
    public void ASaveKeepsHowManyAreStillToCome()
    {
        var (w, mall) = Town();
        w.RunTo(1, 14);
        using var stream = new MemoryStream();
        SaveGame.Save(w, stream);
        stream.Position = 0;
        var copy = SaveGame.Load(stream);
        var there = copy.Buildings[mall.Id]!;
        Assert.Equal((mall.MallState.OutsidePlanned, Came(mall), mall.MallState.OutsideMinutes), (there.MallState.OutsidePlanned, Came(there), there.MallState.OutsideMinutes));
        Assert.True(Came(there) > 0);
        w.RunTo(1, 23);
        copy.RunTo(1, 23);
        Assert.InRange(Came(there), Came(mall) / 2, Came(mall));
        copy.RunTo(2, 0);
        copy.Step();
        Assert.True(copy.Budget.LastOutsideTrade > 0);
    }
}
