using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class WantsTests
{
    private static readonly KindFactors Easy = new(Market: 0.9f, CommuteMinutes: 10, FreightRatio: 1, Vacancy: 0);

    /// <summary>What moved a demand overnight, going by what it was made of yesterday and today.</summary>
    private static WantNote Overnight(Want w, Action<Wants> yesterday, Action<Wants> today)
    {
        var wants = new Wants();
        yesterday(wants);
        wants.CloseDay();
        today(wants);
        return wants.Explain(w);
    }

    private static WantNote Now(Want w, Action<Wants> today)
    {
        var wants = new Wants();
        today(wants);
        return wants.Explain(w);
    }

    private static readonly JobMarket Jobs = new(Vacant: 20, External: 50, OutsideLeft: 30, Unemployed: 40, Population: 4000);

    public static TheoryData<JobMarket, WantCause, WantTurn> HomesMoved => new()
    {
        { Jobs with { Vacant = 90 }, WantCause.OpenJobs, WantTurn.Rose },
        { Jobs with { Vacant = 0 }, WantCause.OpenJobs, WantTurn.Fell },
        { Jobs with { External = 200 }, WantCause.Outsiders, WantTurn.Rose },
        { Jobs with { External = 0 }, WantCause.Outsiders, WantTurn.Fell },
        { Jobs with { OutsideLeft = 100 }, WantCause.OutsideJobs, WantTurn.Rose },
        { Jobs with { OutsideLeft = 0 }, WantCause.OutsideJobs, WantTurn.Fell },
        { Jobs with { Unemployed = 0 }, WantCause.Jobless, WantTurn.Rose },
        { Jobs with { Unemployed = 200 }, WantCause.Jobless, WantTurn.Fell },
        { Jobs with { Population = 8000 }, WantCause.People, WantTurn.Fell },
        { Jobs with { Population = 2000 }, WantCause.People, WantTurn.Rose },
        // two things at once: the one that did more
        { Jobs with { Vacant = 40, Unemployed = 300 }, WantCause.Jobless, WantTurn.Fell },
    };

    [Theory, MemberData(nameof(HomesMoved))]
    public void Homes_SayWhatMovedThem(JobMarket today, WantCause cause, WantTurn turn)
    {
        var n = Overnight(Want.Homes, w => w.Homes(Jobs), w => w.Homes(today));
        Assert.Equal((cause, turn), (n.Cause, n.Turn));
        Assert.Equal(turn == WantTurn.Rose, n.Change > 0);
        Assert.Equal(HomeDemand.Of(today), n.Now);
    }

    [Theory]
    [InlineData(300, 10, 0, 0, WantCause.OpenJobs, WantTurn.High)]
    [InlineData(10, 300, 0, 0, WantCause.Outsiders, WantTurn.High)]
    [InlineData(0, 10, 200, 0, WantCause.OutsideJobs, WantTurn.High)]
    [InlineData(0, 10, 0, 300, WantCause.Jobless, WantTurn.Low)]
    [InlineData(0, 0, 0, 0, WantCause.OpenJobs, WantTurn.Low)]
    public void Homes_WithNothingNew_SayWhatWeighsMost(int vacant, int external, int outside, int jobless, WantCause cause, WantTurn turn)
    {
        var market = new JobMarket(vacant, external, outside, jobless, 4000);
        foreach (var n in new[] { Now(Want.Homes, w => w.Homes(market)), Overnight(Want.Homes, w => w.Homes(market), w => w.Homes(market)) })
            Assert.Equal((cause, turn), (n.Cause, n.Turn));
        Assert.Null(Now(Want.Homes, w => w.Homes(market)).Change);
        Assert.Equal(0, Overnight(Want.Homes, w => w.Homes(market), w => w.Homes(market)).Change);
    }

    [Fact]
    public void Shops_GoByWhoHasNoneNearby()
    {
        Assert.Equal((WantCause.Nobody, 0f), (Now(Want.Shops, w => w.Shops(0, 0)).Cause, Now(Want.Shops, w => w.Shops(0, 0)).Now));
        Assert.Equal(WantTurn.Low, Now(Want.Shops, w => w.Shops(0, 100)).Turn);
        var some = Now(Want.Shops, w => w.Shops(30, 100));
        Assert.Equal((WantCause.ShopNear, WantTurn.High, 30f), (some.Cause, some.Turn, some.Figure));
        Assert.Equal(WantTurn.Rose, Overnight(Want.Shops, w => w.Shops(10, 100), w => w.Shops(30, 100)).Turn);
        // more people without one, but a smaller share: the demand is down
        var fewer = Overnight(Want.Shops, w => w.Shops(30, 100), w => w.Shops(40, 400));
        Assert.Equal((WantTurn.Fell, -20), (fewer.Turn, fewer.Change!.Value));
    }

    [Theory]
    [InlineData(2000, 400, WantCause.Shoppers, WantTurn.Rose)]
    [InlineData(500, 400, WantCause.Shoppers, WantTurn.Fell)]
    [InlineData(1500, 440, WantCause.Malls, WantTurn.Fell)]
    [InlineData(1500, 300, WantCause.Malls, WantTurn.Rose)]
    [InlineData(1500, 400, WantCause.Shoppers, WantTurn.High)]
    public void Malls_SayWhatMovedThem(int people, int needed, WantCause cause, WantTurn turn)
    {
        var n = Overnight(Want.Malls, w => w.Malls(1500, 400), w => w.Malls(people, needed));
        Assert.Equal((cause, turn), (n.Cause, n.Turn));
        Assert.Equal(Malls.Demand(people, needed), n.Now);
    }

    [Fact]
    public void Malls_ThatHaveEnough_SayHowManyShoppersAreMissing()
    {
        var n = Now(Want.Malls, w => w.Malls(1000, 400));
        Assert.Equal((WantCause.Shoppers, WantTurn.Low), (n.Cause, n.Turn));
        Assert.Equal(100, n.Figure, 3);
    }

    public static TheoryData<KindFactors, WantCause, WantTurn> FirmsMoved => new()
    {
        { Easy with { Market = 1f }, WantCause.Market, WantTurn.Rose },
        { Easy with { Market = 0.7f }, WantCause.Market, WantTurn.Fell },
        { Easy with { CommuteMinutes = 70 }, WantCause.Commute, WantTurn.Fell },
        { Easy with { FreightRatio = 2.5f }, WantCause.Freight, WantTurn.Fell },
        { Easy with { Vacancy = 0.4f }, WantCause.Vacancies, WantTurn.Fell },
    };

    [Theory, MemberData(nameof(FirmsMoved))]
    public void Firms_SayWhatMovedThem_AndWhatMovedThemBack(KindFactors worse, WantCause cause, WantTurn turn)
    {
        var k = IndustryKind.Manufacturing;
        var n = Overnight(Wants.Of(k), w => w.Industry(k, Easy), w => w.Industry(k, worse));
        Assert.Equal((cause, turn), (n.Cause, n.Turn));
        var back = Overnight(Wants.Of(k), w => w.Industry(k, worse), w => w.Industry(k, Easy));
        Assert.Equal((cause, turn == WantTurn.Rose ? WantTurn.Fell : WantTurn.Rose), (back.Cause, back.Turn));
        if (cause == WantCause.Market) return;
        // the day after, it is no news but still what weighs most
        var after = Overnight(Wants.Of(k), w => w.Industry(k, worse), w => w.Industry(k, worse));
        Assert.Equal((cause, WantTurn.Low, 0), (after.Cause, after.Turn, after.Change!.Value));
    }

    [Theory]
    [InlineData(0.95f, WantTurn.High)]
    [InlineData(0.65f, WantTurn.Low)]
    public void Firms_WithNothingInTheirWay_GoByTheMarket(float market, WantTurn turn)
    {
        var n = Now(Want.Electronics, w => w.Industry(IndustryKind.Electronics, Easy with { Market = market }));
        Assert.Equal((WantCause.Market, turn), (n.Cause, n.Turn));
    }

    // ---- in a city ----

    private static readonly Adviser[] Three = [Adviser.Homes, Adviser.Shops, Adviser.Industry];

    /// <summary>A town that has just lost its factories.</summary>
    private static SimWorld OutOfWork()
    {
        var w = MallTown.Create(homes: 20, factories: 20);
        foreach (var b in w.Buildings.Where(b => b is { Zone: ZoneType.Industrial }).ToArray()) w.Bulldoze(b!.Cell, b.Cell);
        w.Prebuild(2);
        return w;
    }

    [Fact]
    public void TheFiguresAreThoseOfTheDemandPanel()
    {
        var w = MallTown.Create(homes: 20, factories: 20);
        Assert.Equal(w.DemandR, w.Explain(Want.Homes).Now);
        Assert.Equal(w.DemandCorner, w.Explain(Want.Shops).Now);
        Assert.Equal(w.DemandC, w.Explain(Want.Malls).Now);
        foreach (var k in FirmSpecs.All) Assert.Equal(w.IndustryDemand(k), w.Explain(Wants.Of(k)).Now);
    }

    [Fact]
    public void NobodyIsToldToZoneWhatIsNotWanted()
    {
        foreach (var w in new[] { SimWorld.CreateEmpty(1), OutOfWork(), MallTown.Create(homes: 20, factories: 28, malls: [(100, 3), (102, 3)]) })
            foreach (var who in Three)
            {
                var tip = w.TipFrom(who);
                Assert.NotEqual(WantTip.None, tip.Tip);
                if (tip.Tip is WantTip.Zone or WantTip.EmptyLand) Assert.True(w.Explain(tip.About).Now >= LandSpecs.DemandNeeded, $"{who} {tip} {w.Explain(tip.About)}");
            }
    }

    [Fact]
    public void ShopsWaitForPeople_AndHomesForJobs()
    {
        Assert.Equal(WantTip.MoreHomes, SimWorld.CreateEmpty(1).TipFrom(Adviser.Shops).Tip);
        var w = OutOfWork();
        Assert.True(w.DemandR <= 0, $"demand {w.DemandR}");
        Assert.Equal(WantCause.Jobless, w.Explain(Want.Homes).Cause);
        Assert.Equal(WantTip.MoreJobs, w.TipFrom(Adviser.Homes).Tip);
    }

    [Fact]
    public void KindsThatCannotCome_SayWhatIsInTheWay()
    {
        var w = MallTown.Create(homes: 20, factories: 20);
        // nobody has been to school, and nothing is set aside for lorries
        Assert.Equal(WantCause.Education, w.Explain(Want.Electronics).Cause);
        Assert.Equal(WantCause.NoLand, w.Explain(Want.Logistics).Cause);
        w.TeachEveryone(Schooling.University);
        MallTown.GrowIndustry(w, new(110, MallTown.Y - 1), IndustryKind.Electronics, 1);
        w.Prebuild(1);
        Assert.NotEqual(WantCause.Education, w.Explain(Want.Electronics).Cause);
        Assert.NotEqual(WantCause.NoLand, w.Explain(Want.Electronics).Cause);
    }

    [Fact]
    public void GoodsThatNobodyTakes_CallForLogistics_NotForClearerRoads()
    {
        var w = MallTown.Create(homes: 20, factories: 20);
        w.BeginLeap();
        for (var i = 0; i < 2 * SimClock.TicksPerDay; i++) w.Step();
        var note = w.Explain(Want.Manufacturing);
        Assert.True(note.Figure > 2, $"{note}");
        Assert.Equal(WantCause.Unshipped, note.Cause);
        Assert.Equal(new WantAdvice(WantTip.Unshipped, Want.Manufacturing), w.TipFrom(Adviser.Industry));
    }

    [Fact]
    public void LandThatNobodyHasBuiltOn_ComesBeforeZoningMore()
    {
        var w = MallTown.Create(homes: 10, factories: 28);
        Assert.True(w.DemandR >= LandSpecs.DemandNeeded, $"demand {w.DemandR}");
        Assert.Equal(WantTip.Zone, w.TipFrom(Adviser.Homes).Tip);
        w.PaintZone(new(28, MallTown.Y - 9), new(37, MallTown.Y - 9), ZoneType.Residential, false);
        Assert.Equal(new WantAdvice(WantTip.EmptyLand, Want.Homes, 10), w.TipFrom(Adviser.Homes));
    }

    [Fact]
    public void Yesterday_IsUnknownUntilMidnight_AndAgainAfterLoading()
    {
        var w = MallTown.Create(homes: 20, factories: 20);
        Assert.Null(w.Explain(Want.Homes).Change);
        for (var i = 0; i < MallTown.Day + SimWorld.CityStepTicks; i++) w.Step();
        Assert.NotNull(w.Explain(Want.Homes).Change);
        using var file = new MemoryStream();
        SaveGame.Save(w, file);
        file.Position = 0;
        Assert.Null(SaveGame.Load(file).Explain(Want.Homes).Change);
    }
}
