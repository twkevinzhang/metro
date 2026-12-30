namespace OpenCity.Sim.Tests.City;

/// <summary>Staff who live outside and go shopping before they leave, in a whole city.</summary>
public class AfterWorkTests
{
    private static readonly int Y = MallTown.Y;

    /// <summary>A firm whose staff all come from outside, a garage by it, and a mall down the street or none.</summary>
    private static (SimWorld W, Building Firm, Building? Mall) Town(bool mall = true, int at = 80, bool terminal = false)
    {
        var w = SimWorld.CreateNew(7);
        Array.Clear(w.Water);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(120, Y), 4);
        foreach (var (x, kind) in new[] { (100, BuildingKind.PowerPlant), (102, BuildingKind.WaterPump), (104, BuildingKind.SewagePlant) })
            Assert.True(w.PlaceUtility(new(x, Y + 1), kind));
        var firm = MallTown.GrowIndustry(w, new(60, Y - 1), IndustryKind.Manufacturing, 3);
        if (terminal) Assert.True(w.PlaceUtility(new(62, Y + 1), BuildingKind.CoachTerminal));
        else Assert.True(w.PlaceUtility(new(62, Y + 1), BuildingKind.ParkingGarage));
        var shop = mall ? MallTown.Grow(w, new(at, Y - 1), ZoneType.Commercial, 3) : null;
        for (var i = 0; i < firm.Capacity; i++) w.NewResident(Residents.Outside, firm.Id);
        return (w, firm, shop);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SomeBuyAndPay_AndNobodyIsLeftInTheCity(bool leaping)
    {
        var (w, _, mall) = Town();
        if (leaping) w.BeginLeap();
        w.RunTo(2, 0);
        w.Step();
        var state = mall!.MallState;
        Assert.InRange(state.AfterWorkYesterday, 5, 100);
        Assert.True(state.OutsideByYesterday.Sum() >= state.AfterWorkYesterday);
        Assert.Equal(state.OutsideByYesterday.Sum() * CommerceSpecs.OutsiderPays, w.Budget.LastOutsideTrade);
        // whoever works here is counted at work, not here as well
        w.RecomputeCivic();
        Assert.Equal(state.OutsideByYesterday.Sum() - state.AfterWorkYesterday + w.StaffOf(mall).Outside, w.UnschooledAt(mall));
        w.RunTo(2, 5);
        Assert.Equal(0, w.ParkingOf(mall.Id).Taken);
        Assert.All(Enumerable.Range(0, w.People.Capacity).Where(r => w.People.Alive[r] && w.People.Home[r] == Residents.Outside), r => Assert.Equal(ResidentState.Home, w.People.State[r]));
    }

    [Fact]
    public void WithoutAMall_EverybodyGoesStraightHome()
    {
        var (w, _, _) = Town(mall: false);
        w.BeginLeap();
        w.RunTo(2, 0);
        w.Step();
        Assert.Equal(0, w.Budget.LastOutsideTrade);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("full")]
    public void WhereTheyCannotBuyOrPark_TheyPayNothingAndGetHome(string why)
    {
        var (w, _, mall) = Town();
        w.BeginLeap();
        w.RunTo(1, 6);
        if (why == "full") w.FillSpaces(mall!);
        while (w.Clock.Day < 2)
        {
            if (why == "empty") mall!.Stock = 0;
            w.Step();
        }
        Assert.Equal((0, 0L), (mall!.MallState.AfterWorkYesterday, w.Budget.LastOutsideTrade));
        w.RunTo(2, 5);
        Assert.All(Enumerable.Range(0, w.People.Capacity).Where(r => w.People.Alive[r]), r => Assert.Equal(ResidentState.Home, w.People.State[r]));
    }

    /// <summary>The coach has no car for them: they walk to a mall that is near enough.</summary>
    [Fact]
    public void WhoeverCameByCoach_WalksToTheMall()
    {
        var (w, _, mall) = Town(at: 64, terminal: true);
        w.BeginLeap();
        w.RunTo(3, 0);
        w.Step();
        Assert.True(mall!.MallState.AfterWorkYesterday > 0);
        Assert.True(mall.MallState.OutsideByYesterday[(int)ShopMode.Walk] > 0, string.Join('/', mall.MallState.OutsideByYesterday));
    }

    [Fact]
    public void ASaveMadeWhileTheyShop_LoadsAndGoesOn()
    {
        var (w, _, mall) = Town();
        Assert.True(w.RunUntil(() => mall!.MallState.AfterWork > 3, 2 * MallTown.Day));
        using var stream = new MemoryStream();
        SaveGame.Save(w, stream);
        stream.Position = 0;
        var copy = SaveGame.Load(stream);
        var there = copy.Buildings[mall!.Id]!.MallState;
        Assert.Equal(mall.MallState.AfterWork, there.AfterWork);
        var day = copy.Clock.Day;
        copy.RunTo(day + 1, 0);
        copy.Step();
        Assert.True(there.AfterWorkYesterday >= mall.MallState.AfterWork);
    }
}
