namespace OpenCity.Sim.Tests.City;

/// <summary>Derelict buildings: they come back once what drove everybody out is mended, or come down when the player wants that.</summary>
public class DerelictTests
{
    private const int Y = 80;

    /// <summary>A supplied street with homes along it, some of them up already.</summary>
    private static SimWorld Street(ZoneType zone = ZoneType.Residential)
    {
        var w = SimWorld.CreateNew(11);
        w.Budget.Money = 1_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(60, Y), 4);
        w.PlaceUtility(new(58, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(56, Y + 1), BuildingKind.WaterPump);
        w.PaintZone(new(30, Y - 1), new(50, Y - 1), zone);
        for (var i = 0; i < SimWorld.CityStepTicks * 40; i++) w.Step();
        return w;
    }

    private static List<Building> Zoned(SimWorld w) => w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned }).Select(b => b!).ToList();

    private static void Close(Building b, ExitReason why)
    {
        DerelictClock.Abandon(b.LandState);
        b.Exit = why;
    }

    /// <summary>One night on which those who live there took so long to work.</summary>
    private static void Night(SimWorld w, IEnumerable<Building> homes, float commute)
    {
        foreach (var b in homes) (b.CommuteSumToday, b.CommuteCountToday) = (commute * 1000, 1000);
        HappinessTests.ToMidnight(w);
    }

    [Fact]
    public void WithPowerBack_PeopleReturnAndPayTaxes_AfterFourGoodDays()
    {
        var w = Street();
        w.Bulldoze(new(56, Y + 1), new(59, Y + 2));
        for (var i = 0; i < 5; i++) HappinessTests.ToMidnight(w);
        var gone = Zoned(w);
        Assert.NotEmpty(gone);
        Assert.All(gone, b => Assert.True(b.Abandoned));
        w.Budget.Money = 1_000_000;
        w.PlaceUtility(new(58, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(56, Y + 1), BuildingKind.WaterPump);
        for (var i = 0; i < 3; i++) HappinessTests.ToMidnight(w);
        w = SimWorld.Restore(SaveGame.Capture(w)); // the count goes into the save
        gone = [.. gone.Select(b => w.Buildings[b.Id]!)];
        Assert.All(gone, b => Assert.True(b.Abandoned));
        HappinessTests.ToMidnight(w);
        Assert.All(gone, b => Assert.False(b.Abandoned));
        HappinessTests.ToMidnight(w);
        Assert.Contains(gone, b => b is { Occupants: > 0, TaxPaid: > 0 });
    }

    [Fact]
    public void AfterALongCommute_TheHomesNearbyTellWhetherItIsBetter()
    {
        var w = Street();
        var homes = Zoned(w);
        var gone = homes[0];
        Close(gone, ExitReason.Commute);
        var others = homes.Skip(1).ToList();
        for (var i = 0; i < 2; i++) Night(w, others, 20);
        Assert.Equal(2, gone.LandState.MendedDays);
        Night(w, others, 40);
        Assert.Equal((0, true), (gone.LandState.MendedDays, gone.Abandoned));
        for (var i = 0; i < 4; i++) Night(w, others, 20);
        Assert.False(gone.Abandoned);
    }

    [Fact]
    public void WithNobodyLeftToAsk_TheyGiveItATry()
    {
        var w = Street();
        var homes = Zoned(w);
        foreach (var b in homes) Close(b, ExitReason.Commute);
        for (var i = 0; i < 4; i++) HappinessTests.ToMidnight(w);
        Assert.All(homes, b => Assert.False(b.Abandoned));
    }

    [Fact]
    public void NobodyMovesBack_WhereThePlantHasNoRoomForThem()
    {
        var w = Street();
        var (gone, big) = (Zoned(w)[0], Zoned(w)[1]);
        (gone.Level, big.Level) = (255, 200); // one plant cannot carry both
        Close(gone, ExitReason.Utilities);
        for (var i = 0; i < 5; i++) HappinessTests.ToMidnight(w);
        Assert.True(gone.Abandoned);
    }

    [Theory]
    [InlineData(false, 1_000_000, false)]
    [InlineData(true, 1_000_000, true)]
    [InlineData(true, -1_000_000, false)] // nobody pulls it down for nothing
    public void WhatIsPastSaving_ComesDownOnTheSeventhNight_IfThePlayerWantsIt(bool clears, long money, bool down)
    {
        var w = Street();
        w.ClearDerelicts = clears;
        w.Bulldoze(new(56, Y + 1), new(59, Y + 2));
        var b = Zoned(w)[0];
        Close(b, ExitReason.Utilities);
        for (var i = 0; i < 6; i++) HappinessTests.ToMidnight(w);
        Assert.Same(b, w.BuildingOn(b.Cell));
        w.Budget.Money = money;
        HappinessTests.ToMidnight(w);
        Assert.Equal(down, w.BuildingOn(b.Cell) is null);
        Assert.Equal(ZoneType.Residential, w.Zones[Grid.Index(b.Cell)]);
    }
}
