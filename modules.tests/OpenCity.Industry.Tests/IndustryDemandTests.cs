namespace OpenCity.Sim.Tests;

public class IndustryDemandTests
{
    private const int Day = 5;
    private static readonly KindOutlook Easy = new(CommuteMinutes: 0, FreightRatio: 1, TaxRate: 9, TaxPressure: 0);

    private static KindOutlook[] AllEasy() => [Easy, Easy, Easy, Easy, Easy];

    /// <summary>What keeps firms off each cell, on a map where nothing is set aside.</summary>
    private static IndustryBlock[] NoLand()
    {
        var blocks = new IndustryBlock[Grid.CellCount];
        Array.Fill(blocks, IndustryBlock.NotIndustry);
        return blocks;
    }

    private static IndustryDemand After(KindOutlook[] outlook, Firms? firms = null, IndustryKind[]? land = null, IndustryBlock[]? blocks = null)
    {
        var d = new IndustryDemand(seed: 3);
        d.Update(Day, firms ?? new Firms(), land ?? new IndustryKind[Grid.CellCount], blocks ?? NoLand(), outlook);
        return d;
    }

    [Fact]
    public void EmptyMapWithEasyTraffic_WantsWhatTheMarketGives()
    {
        var d = After(AllEasy());
        foreach (var k in FirmSpecs.All)
        {
            Assert.Equal(d.Market(k, Day), d.Of(k), 5);
            Assert.True(d.Of(k) > 0.5f);
        }
    }

    [Fact]
    public void Market_StaysBetween0_6And1_AndDependsOnlyOnSeedAndDay()
    {
        var (a, b) = (new IndustryDemand(7), new IndustryDemand(7));
        foreach (var k in FirmSpecs.All)
            for (var day = 0; day < 60; day++)
            {
                Assert.InRange(a.Market(k, day), 0.599f, 1.001f);
                Assert.Equal(a.Market(k, day), b.Market(k, day));
                Assert.Equal(a.Market(k, day), a.Market(k, day + FirmSpecs.MarketPeriodDays(k)), 4);
            }
    }

    [Fact]
    public void HigherTax_LowersThatKindOnly()
    {
        var outlook = AllEasy();
        outlook[(int)IndustryKind.Manufacturing] = Easy with { TaxRate = 13, TaxPressure = 0.16f };
        var (before, after) = (After(AllEasy()), After(outlook));
        Assert.Equal(before.Of(IndustryKind.Manufacturing) - 0.16f, after.Of(IndustryKind.Manufacturing), 5);
        Assert.Equal(before.Of(IndustryKind.Electronics), after.Of(IndustryKind.Electronics));
    }

    [Fact]
    public void TaxBeyondWhatAKindBears_StopsItComing()
    {
        foreach (var k in FirmSpecs.All)
        {
            var outlook = AllEasy();
            outlook[(int)k] = Easy with { TaxRate = FirmSpecs.TaxTolerance(k) };
            Assert.True(After(outlook).Of(k) > 0);
            // the rate alone decides, however little it presses
            outlook[(int)k] = Easy with { TaxRate = FirmSpecs.TaxTolerance(k) + 1 };
            Assert.Equal(0, After(outlook).Of(k));
        }
    }

    [Fact]
    public void BadTraffic_HurtsEachKindByWhatItLivesOff()
    {
        var market = After(AllEasy());
        var commute = After([.. AllEasy().Select(o => o with { CommuteMinutes = 75 })]);
        var freight = After([.. AllEasy().Select(o => o with { FreightRatio = 4 })]);
        // what is left of the appetite: 1.4 × access − 0.4, times the market
        foreach (var (k, byCommute, byFreight) in new[]
                 {
                     (IndustryKind.Manufacturing, 0.58f, 0.02f), (IndustryKind.Logistics, 0.86f, -0.26f),
                     (IndustryKind.Electronics, 0.02f, 0.58f), (IndustryKind.Headquarters, -0.4f, 1f),
                 })
        {
            Assert.Equal(market.Market(k, Day) * byCommute, commute.Of(k), 4);
            Assert.Equal(market.Market(k, Day) * byFreight, freight.Of(k), 4);
        }
    }

    [Fact]
    public void OpenJobs_HoldAKindBack_BeyondWhatItTolerates()
    {
        var f = new Firms();
        f.Add(IndustryKind.Manufacturing, 40, staff: 60, jobs: 100);
        f.Add(IndustryKind.Logistics, 41, staff: 86, jobs: 100);
        f.All.Add(null);
        f.All[f.Add(IndustryKind.Manufacturing, 42, staff: 0, jobs: 100)]!.Abandoned = true;
        f.Add(IndustryKind.None, 43, staff: 0, jobs: 100, zone: ZoneType.Commercial);
        var (free, full) = (After(AllEasy()), After(AllEasy(), f));
        Assert.Equal(free.Of(IndustryKind.Manufacturing) - 0.5f, full.Of(IndustryKind.Manufacturing), 5); // 40% open, 15% borne, twice the rest
        Assert.Equal(free.Of(IndustryKind.Logistics), full.Of(IndustryKind.Logistics));
    }

    [Fact]
    public void Keenest_SpeaksForTheKindsThatHaveLand()
    {
        var outlook = AllEasy();
        outlook[(int)IndustryKind.Manufacturing] = Easy with { TaxRate = 20, TaxPressure = 0.44f };
        Assert.True(After(outlook).Keenest > 0); // nothing prepared yet: some kind would come

        var land = new IndustryKind[Grid.CellCount];
        var blocks = NoLand();
        (land[100], blocks[100]) = (IndustryKind.Manufacturing, IndustryBlock.None);
        var d = After(outlook, land: land, blocks: blocks);
        Assert.Equal(d.Of(IndustryKind.Manufacturing), d.Keenest);

        // electronics would come, but not to a town without schools: its land does not count
        (land[101], blocks[101]) = (IndustryKind.Electronics, IndustryBlock.Education);
        d = After(outlook, land: land, blocks: blocks);
        Assert.True(d.Of(IndustryKind.Electronics) > 0);
        Assert.Equal(d.Of(IndustryKind.Manufacturing), d.Keenest);
        blocks[101] = IndustryBlock.None;
        d = After(outlook, land: land, blocks: blocks);
        Assert.Equal(d.Of(IndustryKind.Electronics), d.Keenest);
    }
}
