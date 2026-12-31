namespace OpenCity.Sim.Tests.City;

/// <summary>The two landmarks of the first stage in a running city.</summary>
public class MarketTests
{
    private static readonly int Y = MallTown.Y;
    private const BuildingKind Night = BuildingKind.NightMarket, Trade = BuildingKind.WholesaleMarket;

    private static SimWorld Town(int homes = 8, int factories = 4, params (int x, int level)[] malls)
    {
        var w = MallTown.Create(homes, factories, malls: malls);
        w.Milestones.Reached[0] = 20;
        w.Events.Clear();
        return w;
    }

    private static SimWorld Reload(SimWorld w) => SimWorld.Restore(SaveGame.Capture(w));

    private static Building Put(SimWorld w, BuildingKind kind, int x = 50)
    {
        Assert.True(w.PlaceUtility(new(x, Y + 1), kind));
        w.LightUp();
        return w.LandmarkOf(0)!;
    }

    // ---- one of the two, once ----

    [Theory]
    [InlineData(Night, Trade)]
    [InlineData(Trade, Night)]
    public void OpensWithTheFirstStage_AndTheOtherIsGoneForGood(BuildingKind chosen, BuildingKind other)
    {
        var w = Town();
        w.Milestones.Reached[0] = 0;
        Assert.False(w.PlaceUtility(new(50, Y + 1), chosen));
        w.Milestones.Reached[0] = 20;
        var money = w.Budget.Money;
        Assert.True(w.PlaceUtility(new(50, Y + 1), chosen));
        Assert.Equal((money - 300_000, 1_800), (w.Budget.Money, Specs.UtilityUpkeep(chosen, 3f)));
        w = Reload(w);
        Assert.False(w.MayChoose(0));
        Assert.False(w.PlaceUtility(new(56, Y + 1), other));
        Assert.False(w.PlaceUtility(new(56, Y + 1), chosen));
        // the stages have nothing to do with each other
        Assert.Null(w.Signature);
        w.Milestones.Reached[1] = 20;
        Assert.True(w.MayChooseSignature);
        Assert.True(w.PlaceUtility(new(56, Y + 1), BuildingKind.CentralPark));
        Assert.Equal((chosen, BuildingKind.CentralPark), (w.LandmarkOf(0)!.Kind, w.Signature!.Kind));
    }

    [Theory]
    [InlineData(Night)]
    [InlineData(Trade)]
    public void NothingGetsRidOfIt_ButItMoves(BuildingKind kind)
    {
        var w = Town();
        w.Obey(new PlaceUtility(new(50, Y + 1), kind));
        var id = w.LandmarkOf(0)!.Id;
        w.Obey(new Undo());
        Assert.False(w.Bulldoze(new(51, Y + 2), new(51, Y + 2), byHand: true));
        w.Bulldoze(new(49, Y + 1), new(55, Y + 6));
        w.PlaceRoad(new(52, Y), new(52, Y + 9), 4);
        Assert.Equal(id, w.LandmarkOf(0)?.Id);
        var money = w.Budget.Money;
        w.Obey(new MoveBuilding(id, new(50, Y - 4)));
        Assert.Equal((money - 60_000, new Int2(50, Y - 4)), (w.Budget.Money, w.LandmarkOf(0)!.Cell));
    }

    // ---- the night market ----

    [Fact]
    public void OfAnEvening_PeopleGoThere_PayAtTheGate_AndAreHomeByMidnight()
    {
        var w = Town(homes: 16, malls: (46, 2));
        var market = Put(w, Night);
        w.RunTo(1, 0);
        w.LightUp();
        w.RunTo(1, 17);
        Assert.Equal(0, market.CustomersToday);
        w.RunTo(1, 21);
        Assert.True(w.NightGuestsNow > 0);
        w.RunTo(1, 23);
        var guests = market.CustomersToday;
        Assert.InRange(guests, w.Population / 7 / 2, w.Population / 7 + 1);
        Assert.Equal(guests, market.ArrivedBy.Sum());
        w.RunTo(2, 0);
        Assert.Equal((0, guests * 3L), (w.NightGuestsNow, w.Budget.LastNightMarket));
        Assert.Equal((0, guests), (market.CustomersToday, market.ArrivedByYesterday.Sum()));
        Assert.Equal(guests, w.BustleAt(new(50, Y - 1)) - w.BustleAt(new(50, Y + 40)) is var around && around >= guests ? guests : around);

        w = Reload(w);
        Assert.Equal((guests * 3L, guests), (w.Budget.LastNightMarket, w.LandmarkOf(0)!.ArrivedByYesterday.Sum()));
    }

    [Fact]
    public void AFullMarket_OrOneWithoutPower_SendsPeopleHome()
    {
        var w = Town(homes: 16);
        var market = Put(w, Night);
        w.RunTo(1, 18);
        market.CustomersToday = MarketSpecs.NightGuests;
        w.RunTo(1, 23);
        Assert.Equal((MarketSpecs.NightGuests, 0), (market.CustomersToday, w.NightGuestsNow));
        Assert.True(market.EmptyToday > 0);

        market.Powered = false;
        Assert.Null(w.OpenNightMarket);
    }

    [Fact]
    public void ItsGuests_LetAnApartmentGrow_ThatLacksNothingButPeopleAround()
    {
        var w = Town();
        var home = w.At(28);
        var market = Put(w, Night, 34);
        w.Run(1);
        var before = w.BustleAt(home.Cell);
        // it stands four cells wide: what counts is the way to the nearest of them
        Assert.True(Bustle.Reaches(market.Cell, 4, home.Cell));
        market.ArrivedBy[(int)ShopMode.Walk] = 500;
        market.CustomersToday = 500;
        w.RunTo(w.Clock.Day + 1, 0);
        w.RunTo(w.Clock.Day, 1);
        Assert.True(w.BustleAt(home.Cell) >= before + 400, $"{before} -> {w.BustleAt(home.Cell)}");
    }

    [Fact]
    public void ThePreview_CountsWhoWouldCome()
    {
        var w = Town(homes: 16);
        Assert.InRange(w.NightGuestsAt(new(50, Y + 1)), w.Population / 7 - 1, w.Population / 7 + 1);
        Assert.Equal(0, w.NightGuestsAt(new(50, Y + 30)));
    }

    // ---- the wholesale market ----

    [Fact]
    public void BeforeDawn_ItFillsTheMallsUp_AndIsPaidForWhatWasThereBySix()
    {
        var w = Town(homes: 16, malls: [(46, 3), (48, 3)]);
        var hall = Put(w, Trade, 56);
        w.RunTo(1, 0);
        foreach (var m in w.Malls()) m.Stock = 100;
        w.LightUp();
        w.RunTo(1, 6);
        Assert.All(w.Malls(), m => Assert.InRange(m.Stock, 580, 600));
        Assert.Equal(0, w.WholesaleGoods.Late);
        Assert.InRange(w.WholesaleGoods.InTime, 14, 16);
        var shares = w.WholesaleGoods.SharesInTime;
        Assert.Equal(0, w.DeliveriesOut);
        w.RunTo(1, 12);
        Assert.Equal(0, w.DeliveriesOut);       // enough for the day

        var again = Reload(w);
        Assert.Equal((shares, w.WholesaleGoods.Stock), (again.WholesaleGoods.SharesInTime, again.WholesaleGoods.Stock));
        Assert.All(again.Malls(), m => Assert.Equal(w.Buildings[m.Id]!.Stock, m.Stock));
        w.RunTo(2, 0);
        Assert.Equal(shares / 2, w.Budget.LastWholesale);
        Assert.Equal(600, w.StockCapOf(w.Malls().First()));
        hall.Powered = false;
        w.Run(SimClock.TicksPerGameMinute);
        Assert.Equal(300, w.StockCapOf(w.Malls().First()));
    }

    [Fact]
    public void ForTheNight_ParksKeepHalfTheirYardBack()
    {
        var w = Town(homes: 8, malls: (46, 3));
        var park = MallTown.GrowIndustry(w, new(70, Y + 1), IndustryKind.Logistics, 1);
        Put(w, Trade, 56);
        w.RunTo(1, 18);
        w.LightUp();
        park.FirmState.Waiting = 8;
        w.RunTo(1, 23);
        Assert.True(park.FirmState.Waiting >= 4, $"{park.FirmState.Waiting}");
    }

    [Fact]
    public void ThePreview_CountsTheMallsItsLorriesGetTo()
    {
        var w = Town(homes: 2, malls: [(46, 3), (48, 3)]);
        var (malls, minutes) = w.WholesaleReach(new(56, Y + 1));
        Assert.Equal(2, malls);
        Assert.InRange(minutes, 0.1f, 15f);
        Assert.Equal(0, w.WholesaleReach(new(56, Y + 30)).Malls);
    }
}
