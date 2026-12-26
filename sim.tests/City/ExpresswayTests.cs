using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

/// <summary>An elevated road that leads from the highway into town lets firms win over more people from outside.</summary>
public class ExpresswayTests
{
    private const int X = SimWorld.HighwayX, Y = 40, Town = X + 30;

    /// <summary>A street with firms on it that is joined to the highway well away from an elevated road, which ends above the highway at one side and short of the street at the other.</summary>
    private static SimWorld New()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y + 30), new(Town, Y + 30), 4);
        w.PlaceRoad(new(Town, Y + 30), new(Town, Y), 4);
        w.PlaceRoad(new(Town, Y), new(Town + 12, Y), 4);
        Assert.True(w.PlaceDeck(new(X, Y), new(X + 25, Y), 4));
        var at = Y + 6;
        foreach (var kind in new[] { BuildingKind.PowerPlant, BuildingKind.WaterPump, BuildingKind.SewagePlant, BuildingKind.GarbageDump, BuildingKind.PowerPlant })
            Assert.True(w.PlaceUtility(new(Town + 1, at += 3), kind));
        foreach (var x in new[] { 4, 5, 6, 7, 8 }) MallTown.GrowIndustry(w, new(Town + x, Y + 1), IndustryKind.Manufacturing, 3);
        w.Prebuild(1);
        Assert.True(w.Jobs > 400, $"jobs={w.Jobs}");
        return w;
    }

    private static void Ramp(SimWorld w) => Assert.True(w.PlaceRamp(w.RampFor(new(X + 25, Y), Dir4.E, true)));
    private static void Interchange(SimWorld w) => Assert.True(w.PlaceInterchange(new(X, Y), InterchangeKind.Trumpet));
    private static int Share(SimWorld w, float share) => Math.Max(200, (int)(w.Jobs * share));

    [Fact]
    public void ItTakesBoth_TheInterchangeAndTheWayDown()
    {
        var w = New();
        Assert.Equal(Share(w, 0.5f), w.OutsiderLimit);
        // the street is joined to the highway, but not by way of the elevated road
        Interchange(w);
        Assert.False(w.ExpresswayIntoTown);
        Ramp(w);
        Assert.Equal(Share(w, 0.7f), w.OutsiderLimit);
        w = New();
        Ramp(w);
        Assert.Equal(Share(w, 0.5f), w.OutsiderLimit);
    }

    [Fact]
    public void AnEmptyStreet_IsNoTown()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(Town, Y), new(Town + 12, Y), 4);
        Assert.True(w.PlaceDeck(new(X, Y), new(X + 25, Y), 4));
        Ramp(w);
        Interchange(w);
        Assert.False(w.ExpresswayIntoTown);
        MallTown.GrowIndustry(w, new(Town + 4, Y + 1), IndustryKind.Manufacturing, 1);
        w.Prebuild(1);
        Assert.True(w.ExpresswayIntoTown);
    }

    [Fact]
    public void ItHasToLeadBothWays()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(Town, Y), new(Town + 12, Y), 2);
        Assert.True(w.PlaceDeck(new(X, Y), new(X + 25, Y), 2));
        Ramp(w);
        Interchange(w);
        MallTown.GrowIndustry(w, new(Town + 8, Y + 1), IndustryKind.Manufacturing, 1);
        w.Prebuild(1);
        Assert.True(w.ExpresswayIntoTown);
        Assert.True(w.PlaceOneWay(new(Town + 2, Y), new(Town + 4, Y), false));
        Assert.False(w.ExpresswayIntoTown);
    }

    [Fact]
    public void WhenItGoes_NobodyIsSentHome_AndASaveKeepsTheLimit()
    {
        var w = New();
        Ramp(w);
        Interchange(w);
        w.Prebuild(40);
        var staff = w.ExternalWorkers;
        Assert.True(staff > w.Jobs / 2, $"{staff} of {w.Jobs}");
        Assert.True(staff <= w.OutsiderLimit, $"{staff} of {w.OutsiderLimit}");
        Assert.Equal(w.OutsiderLimit, SimWorld.Restore(SaveGame.Capture(w)).OutsiderLimit);
        Assert.True(w.Bulldoze(new(X + 1, Y), new(X + 1, Y)));
        w.Prebuild(3);
        Assert.Equal(Share(w, 0.5f), w.OutsiderLimit);
        Assert.Equal(staff, w.ExternalWorkers);
    }
}
