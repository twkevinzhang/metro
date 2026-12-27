namespace OpenCity.Sim.Tests;

/// <summary>People from off the map bring crime, fires and calls for an ambulance to the place they are at.</summary>
public class OutsidersTests
{
    private const int Minute = SimClock.TicksPerGameMinute;

    private static (Town T, int With, int Without) Two(int population = 5_000)
    {
        var t = new Town { People = new(population, population, 0, 0) };
        int with = t.AddZoned(ZoneType.Commercial, 70, occupants: 300), without = t.AddZoned(ZoneType.Commercial, 100, occupants: 300);
        t.LookOver();
        Assert.Equal((t.States[with]!.Crime, t.States[with]!.FireRisk), (t.States[without]!.Crime, t.States[without]!.FireRisk));
        t.Houses[with]!.Outsiders = 100;
        t.LookOver();
        return (t, with, without);
    }

    [Fact]
    public void AHundredOfThem_AddATenthToCrime_AndATwentiethToFire()
    {
        var (t, with, without) = Two();
        Assert.Equal(t.States[without]!.Crime + 0.1f, t.States[with]!.Crime, 5);
        Assert.Equal(t.States[without]!.FireRisk + 0.05f, t.States[with]!.FireRisk, 5);
        // once people of the city have their jobs it is as before
        t.Houses[with]!.Outsiders = 0;
        t.LookOver();
        Assert.Equal((t.States[without]!.Crime, t.States[without]!.FireRisk), (t.States[with]!.Crime, t.States[with]!.FireRisk));
    }

    [Fact]
    public void InAVillage_TheyChangeNothing()
    {
        var (t, with, _) = Two(population: 1_000);
        Assert.Equal((0f, 0f), (t.States[with]!.Crime, t.States[with]!.FireRisk));
        for (var m = 1; m <= 3_000; m++) t.Civic.Emergency.Minute(m);
        Assert.Equal(0, t.Civic.Emergency.CallsToday);
    }

    /// <summary>Nobody else in the city calls: its only homes are none, and the other shop has only people of the city in it.</summary>
    [Fact]
    public void ShopsCallAnAmbulance_ByHowManyOfThemThereAre()
    {
        var (t, _, _) = Two();
        // 0.5 * 0.00014 a minute
        t.Emergencies.Doubles.Enqueue(0.99); // no fire
        t.Emergencies.Doubles.Enqueue(0.00006);
        t.Civic.Emergency.Minute(1);
        Assert.Equal(new Int2(70, 81), Assert.Single(t.Civic.Emergency.Calls).Cell);
        t.Civic.Emergency.StartCall(new(100, 81));
        Assert.Equal(2, t.Civic.Emergency.CallsToday);
    }

    [Fact]
    public void ShopsPayLess_ForEachOneNobodySaved_UpToALimit_AndHomesDoNot()
    {
        var (t, shop, _) = Two();
        var home = t.AddHome(80);
        void Miss(int x)
        {
            Assert.True(t.Civic.Emergency.StartCall(new(x, 81)));
            t.Clock.Tick += CivicSpecs.CallWaitMinutes * Minute;
            t.Civic.Emergency.Minute(1);
        }
        float Lost(int id) => CivicServices.UnsavedLoss(t.States[id]!);
        Miss(80);
        Assert.Equal((0f, 1), (Lost(home), t.Civic.Emergency.MissedToday));
        Miss(70);
        Assert.Equal(0.1f, Lost(shop), 5);
        for (var i = 0; i < 4; i++) Miss(70);
        Assert.Equal(0.3f, Lost(shop), 5);
    }
}
