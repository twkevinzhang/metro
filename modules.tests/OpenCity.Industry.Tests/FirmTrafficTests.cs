namespace OpenCity.Sim.Tests;

public class FirmTrafficTests
{
    [Fact]
    public void QuietDay_LooksEasy()
    {
        var t = new FirmTraffic();
        Assert.Equal((0f, 1f), (t.CommuteMinutes(IndustryKind.Logistics), t.FreightRatio(IndustryKind.Logistics)));
        t.CloseDay(new Firms(), []);
        Assert.Equal((0f, 1f), (t.CommuteMinutes(IndustryKind.Logistics), t.FreightRatio(IndustryKind.Logistics)));
    }

    [Fact]
    public void Commutes_AreAveragedPerKind_AndStartAfreshEachDay()
    {
        var t = new FirmTraffic();
        t.CountCommute(IndustryKind.Electronics, 20);
        t.CountCommute(IndustryKind.Electronics, 50);
        t.CountCommute(IndustryKind.Logistics, 10);
        t.CountCommute(IndustryKind.None, 90); // a shop's staff
        Assert.Equal(0, t.CommuteMinutes(IndustryKind.Electronics)); // yesterday's figure, until midnight
        t.CloseDay(new Firms(), []);
        Assert.Equal((35f, 10f, 0f), (t.CommuteMinutes(IndustryKind.Electronics), t.CommuteMinutes(IndustryKind.Logistics), t.CommuteMinutes(IndustryKind.None)));
        t.CloseDay(new Firms(), []);
        Assert.Equal(0, t.CommuteMinutes(IndustryKind.Electronics));
    }

    [Fact]
    public void Freight_IsScoredPerFirm_AndWeighedPerKind()
    {
        var f = new Firms();
        var (a, b, idle) = (f.Add(IndustryKind.Manufacturing, 40), f.Add(IndustryKind.Manufacturing, 41), f.Add(IndustryKind.Logistics, 42));
        f.All.Add(null);
        f.All[b]!.Abandoned = true; // what it sent before it closed still counts
        (f.All[a]!.State.FreightMean, f.All[a]!.State.FreightActualToday, f.All[a]!.State.FreightTripsToday) = (50, 300, 3);
        (f.All[b]!.State.FreightMean, f.All[b]!.State.FreightActualToday, f.All[b]!.State.FreightTripsToday) = (100, 400, 1);
        f.All[idle]!.State.FreightRatio = 3;
        var t = new FirmTraffic();
        t.CloseDay(f, f.StatesNow);
        Assert.Equal([2f, 4f, 1f], new[] { a, b, idle }.Select(i => f.All[i]!.State.FreightRatio));
        Assert.Equal((700f / 250f, 1f), (t.FreightRatio(IndustryKind.Manufacturing), t.FreightRatio(IndustryKind.Logistics)));
        Assert.Equal((0f, 0, 50f), (f.All[a]!.State.FreightActualToday, f.All[a]!.State.FreightTripsToday, f.All[a]!.State.FreightMean));
    }

    [Fact]
    public void GoodsNobodyTakes_CountAsTheWorstDay()
    {
        var f = new Firms();
        var (stuck, half) = (f.Add(IndustryKind.Manufacturing, 40), f.Add(IndustryKind.Electronics, 41));
        (f.All[stuck]!.State.FreightSteps, f.All[stuck]!.State.StrandedSteps) = (10, 10); // never sent a lorry
        (f.All[half]!.State.FreightMean, f.All[half]!.State.FreightActualToday, f.All[half]!.State.FreightTripsToday) = (50, 100, 2);
        (f.All[half]!.State.FreightSteps, f.All[half]!.State.StrandedSteps) = (10, 5); // its lorries got through, half the day there was nowhere to send them
        var t = new FirmTraffic();
        t.CloseDay(f, f.StatesNow);
        Assert.Equal([Shared.FreightAwful, 2.5f], new[] { stuck, half }.Select(i => f.All[i]!.State.FreightRatio));
        Assert.Equal((Shared.FreightAwful, 2.5f), (t.FreightRatio(IndustryKind.Manufacturing), t.FreightRatio(IndustryKind.Electronics)));
        t.CloseDay(f, f.StatesNow);
        Assert.Equal(1f, f.All[stuck]!.State.FreightRatio); // a new day
    }

    [Fact]
    public void SavedInTheMiddleOfADay_GoesOnWhereItWas()
    {
        var f = new Firms();
        var firm = f.Add(IndustryKind.Manufacturing, 40);
        (f.All[firm]!.State.FreightMean, f.All[firm]!.State.FreightActualToday, f.All[firm]!.State.FreightTripsToday) = (50, 100, 1);
        var t = new FirmTraffic();
        t.CountCommute(IndustryKind.Manufacturing, 40);
        t.CloseDay(f, f.StatesNow);
        t.CountCommute(IndustryKind.Manufacturing, 20);
        var saved = t.Capture();
        t.CountCommute(IndustryKind.Manufacturing, 90); // the save has figures of its own

        var r = new FirmTraffic();
        r.Restore(saved);
        Assert.Equal((40f, 2f), (r.CommuteMinutes(IndustryKind.Manufacturing), r.FreightRatio(IndustryKind.Manufacturing)));
        r.CountCommute(IndustryKind.Manufacturing, 30);
        r.CloseDay(new Firms(), []);
        Assert.Equal(25, r.CommuteMinutes(IndustryKind.Manufacturing));
    }

    [Fact]
    public void SaveOfAnotherShape_IsLeftAlone()
    {
        var t = new FirmTraffic();
        t.Restore(new SavedFirmTraffic([9, 9, 9, 9, 9], [9, 9, 9, 9, 9], [9, 9, 9, 9, 9], [9]));
        Assert.Equal((0f, 1f), (t.CommuteMinutes(IndustryKind.Manufacturing), t.FreightRatio(IndustryKind.Manufacturing)));
    }
}
