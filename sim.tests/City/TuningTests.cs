namespace OpenCity.Sim.Tests.City;

/// <summary>The figures of <see cref="Tuning"/> take hold in a running city.</summary>
public class TuningTests
{
    /// <summary>Most people seen in one car over the first morning.</summary>
    private static double FullestCar(int seats)
    {
        var w = DemoCity.Create(42, 20);
        w.Tuning.CarSeats = seats;
        var most = 0.0;
        for (var i = 0; i < SimClock.TicksPerDay / 6; i++)
        {
            w.Step();
            if (w.CarsWithPeople > 0) most = Math.Max(most, w.PeopleInCars / (double)w.CarsWithPeople);
        }
        return most;
    }

    [Fact] public void CarSeats_LimitWhoSharesACar()
    {
        Assert.Equal(1, FullestCar(1));
        Assert.True(FullestCar(6) > 1);
    }

    /// <summary>By default a park of this level has two out at once (see SupplyTests).</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void LogisticsLorries_LimitAParksOwnFleet(int allowed)
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 3);
        w.Tuning.LogisticsLorries = [5, 5, allowed];
        var most = 0;
        for (var i = 0; i < MallTown.Day / 2; i++)
        {
            w.Step();
            most = Math.Max(most, w.LorriesOut(park.Id));
        }
        Assert.Equal(allowed, most);
    }

    /// <summary>At the usual pace a park of this level never has more than two out, however large its fleet.</summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(10, 4, 8)]
    public void LogisticsPace_SetsHowOftenAParkSendsItsLorries(double pace, int atLeast, int atMost)
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 3);
        w.Tuning.LogisticsLorries = [8, 8, 8];
        w.Tuning.LogisticsPace = pace;
        var most = 0;
        for (var i = 0; i < MallTown.Day / 2; i++)
        {
            w.Step();
            most = Math.Max(most, w.LorriesOut(park.Id));
        }
        Assert.InRange(most, atLeast, atMost);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(90)]
    public void SignalCycle_SetsHowLongAStreetKeepsGreen(double cycle)
    {
        var s = new SolidTraffic(new RoadNetwork(), [], _ => null!) { FixedSignals = true, SignalCycle = cycle };
        var cell = Grid.Index(20, 20);
        var changes = new List<double>();
        for (var t = 0.5; t < 400; t++)
            if (s.GreenAt(cell, 0, t) != s.GreenAt(cell, 0, t + 1)) changes.Add(t);
        Assert.All(changes.Zip(changes.Skip(1)), p => Assert.Equal(cycle / 2, p.Second - p.First));
        for (var t = 0.5; t < 200; t++) Assert.True(s.GreenAt(cell, 1, s.NextGreen(cell, 1, t) + 0.01));
    }
}
