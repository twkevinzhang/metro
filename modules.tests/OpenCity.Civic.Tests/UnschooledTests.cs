namespace OpenCity.Sim.Tests;

/// <summary>People without schooling bring crime, fires and calls for an ambulance to the place they are at.</summary>
public class UnschooledTests
{
    private const int Minute = SimClock.TicksPerGameMinute;

    private static (Town T, int With, int Without) Two(int population = 5_000)
    {
        var t = new Town { People = new(population, population, 0, 0) };
        int with = t.AddZoned(ZoneType.Commercial, 70, occupants: 300), without = t.AddZoned(ZoneType.Commercial, 100, occupants: 300);
        t.LookOver();
        Assert.Equal((t.States[with]!.Crime, t.States[with]!.FireRisk), (t.States[without]!.Crime, t.States[without]!.FireRisk));
        t.Houses[with]!.Unschooled = 100;
        t.LookOver();
        return (t, with, without);
    }

    [Fact]
    public void AHundredOfThem_AddTheSame_WhereverTheyAre_AndNothingOnceSchooled()
    {
        // on good land, so that nothing runs into the ceiling
        var t = new Town { People = new(5_000, 5_000, 0, 0) };
        int[] homes = [t.AddHome(70, occupants: 200), t.AddHome(75, occupants: 200)], shops = [t.AddZoned(ZoneType.Commercial, 100, occupants: 200), t.AddZoned(ZoneType.Commercial, 105, occupants: 200)];
        foreach (var h in t.Houses) h!.LandValue = 1;
        (t.Houses[homes[0]]!.Unschooled, t.Houses[shops[0]]!.Unschooled) = (50, 50);
        t.LookOver();
        foreach (var pair in new[] { homes, shops })
        {
            Assert.Equal(t.States[pair[1]]!.Crime + 0.4f, t.States[pair[0]]!.Crime, 5);
            Assert.Equal(t.States[pair[1]]!.FireRisk + 0.2f, t.States[pair[0]]!.FireRisk, 5);
        }
        (t.Houses[homes[0]]!.Unschooled, t.Houses[shops[0]]!.Unschooled) = (0, 0);
        t.LookOver();
        foreach (var pair in new[] { homes, shops })
            Assert.Equal((t.States[pair[1]]!.Crime, t.States[pair[1]]!.FireRisk), (t.States[pair[0]]!.Crime, t.States[pair[0]]!.FireRisk));
    }

    /// <summary>A station looks after 8,000: 4,000 of whom half have no schooling are as many.</summary>
    [Theory]
    [InlineData(8_000, 0, 1f)]
    [InlineData(4_000, 2_000, 1f)]
    [InlineData(4_000, 4_000, 8f / 12)]
    public void EachKeepsTheServicesAsBusyAsThree(int heads, int unschooled, float cover)
    {
        var t = new Town { People = new(5_000, heads, 0, 0, unschooled) };
        t.Add(BuildingKind.PoliceStation, 60, size: 2);
        t.LookOver();
        Assert.Equal(cover, t.Civic.Coverage.Police.Cover, 5);
    }

    [Fact]
    public void InAVillage_TheyChangeNothing()
    {
        var (t, with, _) = Two(population: 1_000);
        Assert.Equal((0f, 0f), (t.States[with]!.Crime, t.States[with]!.FireRisk));
        for (var m = 1; m <= 3_000; m++) t.Civic.Emergency.Minute(m);
        Assert.Equal(0, t.Civic.Emergency.CallsToday);
    }

    /// <summary>Nobody else in the city calls: its only homes are none, and the other shop has only schooled people in it.</summary>
    [Fact]
    public void ShopsCallAnAmbulance_ByHowManyOfThemThereAre()
    {
        var (t, _, _) = Two();
        // 4 * 0.00014 a minute
        t.Emergencies.Doubles.Enqueue(0.99); // no fire
        t.Emergencies.Doubles.Enqueue(0.0005);
        t.Civic.Emergency.Minute(1);
        Assert.Equal(new Int2(70, 81), Assert.Single(t.Civic.Emergency.Calls).Cell);
        t.Civic.Emergency.StartCall(new(100, 81));
        Assert.Equal(2, t.Civic.Emergency.CallsToday);
    }

    [Fact]
    public void EachOneNobodySaved_IsCounted_AtHomesToo()
    {
        var (t, shop, _) = Two();
        var home = t.AddHome(80);
        foreach (var x in new[] { 80, 70, 70 })
        {
            Assert.True(t.Civic.Emergency.StartCall(new(x, 81)));
            t.Clock.Tick += CivicSpecs.CallWaitMinutes * Minute;
            t.Civic.Emergency.Minute(1);
        }
        Assert.Equal((1, 2), (t.States[home]!.Unsaved, t.States[shop]!.Unsaved));
    }
}
