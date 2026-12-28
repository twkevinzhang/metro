using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

/// <summary>When the people take to the streets, which street, and what comes of it.</summary>
public class ProtestTests
{
    private static readonly int Y = Grid.Size / 2;
    private const int Angry = 5_000;

    /// <summary>One street in from the highway, and a block of streets with a dead end behind it.</summary>
    internal static SimWorld Town(bool plants = false)
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 50_000_000;
        Assert.True(w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(70, Y), 4));
        Assert.True(w.PlaceRoad(new(40, Y + 8), new(60, Y + 8), 2));
        foreach (var x in new[] { 40, 50, 60 }) Assert.True(w.PlaceRoad(new(x, Y), new(x, Y + 8), 2));
        if (!plants) return w;
        foreach (var (x, kind) in new[] { (16, BuildingKind.PowerPlant), (18, BuildingKind.WaterPump), (20, BuildingKind.SewagePlant), (22, BuildingKind.GarbageDump) })
            Assert.True(w.PlaceUtility(new(x, Y + 1), kind));
        return w;
    }

    internal static Building Shop(SimWorld w, int x, long tax, int y = 0)
    {
        var b = MallTown.Grow(w, new(x, y == 0 ? Y - 1 : y), ZoneType.Commercial, 1, low: true);
        b.TaxPaid = tax;
        return b;
    }

    private static int[] Cells(int x0, int x1, int y) => [.. Enumerable.Range(x0, x1 - x0 + 1).Select(x => Grid.Index(x, y))];

    /// <summary>What midnight finds.</summary>
    internal static void Feel(SimWorld w, float happiness, int people = Angry)
    {
        (w.CityHappiness, w.Population) = (happiness, people);
        w.DecideProtest();
    }

    internal static void To(SimWorld w, int hour, int minute = 0)
    {
        while (w.Clock.MinuteOfDay != hour * 60 + minute) w.Clock.Tick++;
        w.Clock.Tick--;
        w.Step();
    }

    /// <summary>Lets six o'clock strike.</summary>
    internal static void Morning(SimWorld w) => w.ProtestMinute(SimWorld.ProtestAt);

    private static SimWorld Protesting(out Building shop)
    {
        var w = Town();
        shop = Shop(w, 45, 100);
        Feel(w, 0.3f);
        Morning(w);
        Assert.NotNull(w.ProtestNow);
        return w;
    }

    // ---- where ----

    [Fact]
    public void Picks_TheStretchThatPaysMost()
    {
        var w = Town();
        Shop(w, 45, 60);
        Shop(w, 46, 60);
        Shop(w, 55, 100);
        Assert.Equal(Cells(41, 49, Y), w.RichestStretch()!.Order());
    }

    [Fact]
    public void ATie_GoesToTheLowestCell()
    {
        var w = Town();
        Shop(w, 55, 100);
        Shop(w, 45, 100);
        Assert.Equal(Cells(41, 49, Y), w.RichestStretch()!.Order());
    }

    [Fact]
    public void SkipsOne_ThatCutsOthersOff()
    {
        var w = Town();
        Shop(w, 30, 1_000);
        Shop(w, 55, 10);
        Assert.Equal(Cells(51, 59, Y), w.RichestStretch()!.Order());
    }

    [Fact]
    public void WhereEachCutsSomebodyOff_ItIsTheOneThatCutsOffFewest()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 50_000_000;
        Assert.True(w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(70, Y), 4));
        foreach (var x in new[] { 40, 60 }) Assert.True(w.PlaceRoad(new(x, Y), new(x, Y + 8), 2));
        Shop(w, 30, 1_000);
        Shop(w, 50, 10);
        MallTown.Grow(w, new(61, Y + 8), ZoneType.Commercial, 1, low: true);
        MallTown.Grow(w, new(61, Y + 7), ZoneType.Commercial, 1, low: true);
        Assert.Equal(Cells(41, 59, Y), w.RichestStretch()!.Order());
    }

    [Fact]
    public void TheOnlyStreet_IsPickedAllTheSame()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 50_000_000;
        Assert.True(w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(40, Y), 4));
        Shop(w, 30, 10);
        Assert.Contains(Grid.Index(30, Y), w.RichestStretch()!);
    }

    [Fact]
    public void SkipsBridges()
    {
        var w = Town();
        Shop(w, 45, 100);
        Shop(w, 55, 10);
        w.Water[Grid.Index(47, Y)] = true;
        Assert.Equal(Cells(51, 59, Y), w.RichestStretch()!.Order());
    }

    [Fact]
    public void WithoutBuildings_PicksNone_AndWithoutTax_WhereTheyStand()
    {
        var w = Town();
        Assert.Null(w.RichestStretch());
        Shop(w, 45, 0);
        Assert.Contains(Grid.Index(45, Y), w.RichestStretch()!);
        Feel(w, 0.1f);
        Morning(w);
        Assert.NotNull(w.ProtestNow);
    }

    // ---- when ----

    [Fact]
    public void Below60_ItBeginsAtSix_NotBefore()
    {
        var w = Town();
        var shop = Shop(w, 45, 0);
        To(w, 0, 1);
        shop.TaxPaid = 100;
        Feel(w, 0.59f);
        To(w, 5, 59);
        Assert.Null(w.ProtestNow);
        To(w, 6);
        Assert.Equal((w.Clock.Day, 9), (w.ProtestNow!.SinceDay, w.ProtestNow.Cells.Length));
        Assert.All(Cells(41, 49, Y), c => Assert.True(w.Roads.Closed[c]));
        Assert.Equal(9, w.Roads.Closed.Count(c => c));
    }

    [Fact]
    public void Between60And70_ItNeitherBeginsNorEnds()
    {
        var calm = Town();
        Shop(calm, 45, 100);
        Feel(calm, 0.65f);
        Morning(calm);
        Assert.Null(calm.ProtestNow);
        var w = Protesting(out _);
        Feel(w, 0.69f);
        Morning(w);
        Assert.NotNull(w.ProtestNow);
    }

    [Fact]
    public void At70_ItEndsAtSix()
    {
        var w = Protesting(out var shop);
        Feel(w, 0.7f);
        Assert.True(w.InProtest(shop));
        Morning(w);
        Assert.Null(w.ProtestNow);
        Assert.DoesNotContain(true, w.Roads.Closed);
        Assert.False(w.InProtest(shop));
    }

    [Fact]
    public void AVillage_NeverProtests()
    {
        var w = Town();
        Shop(w, 45, 100);
        Feel(w, 0.1f, 1_999);
        Morning(w);
        Assert.Null(w.ProtestNow);
        Feel(w, 0.1f, 2_000);
        Morning(w);
        Assert.NotNull(w.ProtestNow);
    }

    [Fact]
    public void ItStaysWhereItIs_ThoughAnotherStreetPaysMoreByNow()
    {
        var w = Protesting(out _);
        Shop(w, 55, 9_000);
        Feel(w, 0.3f);
        Morning(w);
        Assert.Contains(Grid.Index(45, Y), w.ProtestNow!.Cells);
    }

    // ---- saving ----

    private static SaveGame.Data Saved(SimWorld w)
    {
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        return System.Text.Json.JsonSerializer.Deserialize<SaveGame.Data>(s.ToArray())!;
    }

    [Fact]
    public void AProtest_SurvivesSaving()
    {
        var w = Lived(out var there, out var elsewhere);
        there.TaxPaid = 1_000;
        HappinessTests.ToMidnight(w);
        there.TaxPaid = 1_000;
        Feel(w, 0.3f);
        Morning(w);
        HappinessTests.ToMidnight(w);
        Feel(w, 0.9f);
        var again = SimWorld.Restore(Saved(w));
        Assert.Equal(w.ProtestNow!.Cells, again.ProtestNow!.Cells);
        Assert.Equal(w.ProtestNow.SinceDay, again.ProtestNow.SinceDay);
        Assert.Equal(w.Roads.Closed, again.Roads.Closed);
        Assert.Equal((w.CityHappiness, w.CityHappinessBefore, w.HappinessParts, w.ProtestLossYesterday), (again.CityHappiness, again.CityHappinessBefore, again.HappinessParts, again.ProtestLossYesterday));
        foreach (var b in new[] { there, elsewhere })
        {
            var home = again.Buildings[b.Id]!.Happiness;
            Assert.NotNull(home.Before);
            Assert.Equal((b.Happiness.Value, b.Happiness.Before), (home.Value, home.Before));
        }
        // what midnight decided still happens
        Morning(again);
        Assert.Null(again.ProtestNow);
    }

    [Fact]
    public void ANewHome_GoesByTheSameAverage_AfterLoading()
    {
        var w = Lived(out var there, out _);
        HappinessTests.ToMidnight(w);
        there.TaxPaid = 1_000;
        Feel(w, 0.3f);
        Morning(w);
        var again = SimWorld.Restore(Saved(w));
        foreach (var it in new[] { w, again })
        {
            var late = MallTown.Grow(it, new(56, Y - 1), ZoneType.Residential, 2);
            it.Prebuild(20);
            HappinessTests.ToMidnight(it);
            Assert.NotNull(late.Happiness.Before);
        }
        Assert.Equal(w.BuildingOn(new(56, Y - 1))!.Happiness.Before, again.BuildingOn(new(56, Y - 1))!.Happiness.Before);
    }

    [Fact]
    public void AnOldSave_KnowsNoHappiness_AndHasNoProtest()
    {
        var w = Lived(out _, out _);
        var d = Saved(w);
        Assert.Null(d.Mood);
        var again = SimWorld.Restore(d);
        Assert.Null(again.CityHappiness);
        Morning(again);
        Assert.Null(again.ProtestNow);
    }

    // ---- what comes of it ----

    private static SimWorld Lived(out Building there, out Building elsewhere)
    {
        var w = Town(plants: true);
        there = MallTown.Grow(w, new(45, Y - 1), ZoneType.Residential, 2);
        elsewhere = MallTown.Grow(w, new(55, Y - 1), ZoneType.Residential, 2);
        for (var i = 0; i < 4; i++) MallTown.Grow(w, new(24 + i, Y - 1), ZoneType.Industrial, 2);
        w.Prebuild(40);
        Assert.True(there.Occupants > 0 && elsewhere.Occupants > 0);
        return w;
    }

    [Fact]
    public void TheFrontage_PaysNothing_AndTheLossIsBooked()
    {
        var w = Lived(out var there, out var elsewhere);
        there.TaxPaid = 1_000_000;
        Feel(w, 0.3f);
        Morning(w);
        Assert.True(w.InProtest(there));
        Assert.False(w.InProtest(elsewhere));
        HappinessTests.ToMidnight(w);
        Assert.Equal((0, w.TaxOf(there)), (there.TaxPaid, w.ProtestLossYesterday));
        Assert.True(w.ProtestLossYesterday > 0);
        Assert.Equal(w.TaxOf(elsewhere), elsewhere.TaxPaid);
        Feel(w, 0.9f);
        Morning(w);
        HappinessTests.ToMidnight(w);
        Assert.Equal((w.TaxOf(there), 0), (there.TaxPaid, w.ProtestLossYesterday));
    }

    [Fact]
    public void TheFrontage_HasNoBadDays()
    {
        var w = Protesting(out var shop);
        var other = Shop(w, 55, 0);
        for (var i = 0; i < 5; i++)
        {
            Feel(w, 0.3f);
            HappinessTests.ToMidnight(w);
        }
        // neither has power nor water
        Assert.Equal((false, true), (shop.Abandoned, other.Abandoned));
        Assert.Equal(0, shop.BadDays);
    }

    [Fact]
    public void WhatTheProtestMakesWorse_DoesNotCount_ButWhatGetsBetterDoes()
    {
        var w = Lived(out var there, out var home);
        void Day(float commute)
        {
            (home.CommuteSumToday, home.CommuteCountToday) = (commute * 10, 10);
            HappinessTests.ToMidnight(w);
        }
        there.TaxPaid = 1_000;
        Day(35);
        var usual = home.Happiness.Value;
        Feel(w, 0.3f);
        Morning(w);
        Day(60);
        Assert.Equal(60, home.CommuteYesterday);
        Assert.True(home.Happiness.Value >= usual);
        Day(20);
        Assert.True(home.Happiness.Value > usual + 0.2f);
        // once it is over, the day counts as it was
        Feel(w, 0.9f);
        Morning(w);
        Day(60);
        Assert.True(home.Happiness.Value < usual);
    }

    [Fact]
    public void AHomeBuiltMeanwhile_StartsFromTheCitysAverage()
    {
        var w = Lived(out var there, out var elsewhere);
        there.TaxPaid = 1_000;
        foreach (var h in new[] { there, elsewhere }) (h.CommuteSumToday, h.CommuteCountToday) = (240, 10);
        HappinessTests.ToMidnight(w);
        Feel(w, 0.3f);
        Morning(w);
        var late = MallTown.Grow(w, new(56, Y - 1), ZoneType.Residential, 2);
        w.Prebuild(20);
        Assert.True(late.Occupants > 0);
        (late.CommuteSumToday, late.CommuteCountToday) = (600, 10);
        HappinessTests.ToMidnight(w);
        Assert.Equal(24, late.Happiness.Before!.Value.Commute, 1);
        Assert.True(late.Happiness.Value > Happiness.CommuteWeight * Happiness.CommuteMark(25));
    }

    [Fact]
    public void AStreetTornUp_OpensAtOnce_AndTheProtestMovesNextMorning()
    {
        var w = Protesting(out _);
        Shop(w, 55, 10);
        Assert.True(w.Bulldoze(new(45, Y), new(45, Y)));
        Assert.False(w.Roads.Closed[Grid.Index(45, Y)]);
        Assert.Equal(8, w.ProtestNow!.Cells.Length);
        Feel(w, 0.3f);
        Morning(w);
        Assert.Equal(Cells(51, 59, Y), w.ProtestNow!.Cells.Order());
        Assert.Equal(9, w.Roads.Closed.Count(c => c));
    }

    [Fact]
    public void AJunctionBuiltIntoIt_IsNotClosed()
    {
        var w = Protesting(out _);
        Assert.True(w.PlaceRoad(new(45, Y), new(45, Y + 3), 2));
        Assert.True(w.Roads.IsIntersection(Grid.Index(45, Y)));
        Assert.False(w.Roads.Closed[Grid.Index(45, Y)]);
        Assert.DoesNotContain(Grid.Index(45, Y), w.ProtestNow!.Cells);
    }

    /// <summary>A dead end one cell long becomes a side of the ring, and nobody may shut the ring.</summary>
    [Fact]
    public void ALargeRoundaboutBuiltOverIt_IsNotClosed()
    {
        var w = Town();
        Int2 end = new(50, Y - 1);
        Assert.True(w.PlaceRoad(end, end, 2));
        Shop(w, 51, 100).AccessCell = Grid.Index(end);
        Feel(w, 0.3f);
        Morning(w);
        Assert.Equal([Grid.Index(end)], w.ProtestNow!.Cells);
        Assert.True(w.PlaceRoundabout(new(50, Y), RoundaboutSize.Large));
        Assert.True(w.Roads.IsRing(Grid.Index(end)));
        Assert.DoesNotContain(true, w.Roads.Closed);
        Assert.Empty(w.ProtestNow!.Cells);
    }

    [Fact]
    public void AllOfItTornUp_WithNothingElseThatPays_EndsIt()
    {
        var w = Protesting(out _);
        Assert.True(w.Bulldoze(new(41, Y - 1), new(49, Y)));
        Assert.DoesNotContain(true, w.Roads.Closed);
        Morning(w);
        Assert.Null(w.ProtestNow);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Garbage_IsStillFetched_BeyondTheClosedStreet(bool leaping)
    {
        var w = Town(plants: true);
        List<Building> on = [], beyond = [];
        for (var x = 41; x < 49; x++) on.Add(MallTown.Grow(w, new(x, Y - 1), ZoneType.Residential, 2));
        for (var x = 51; x < 59; x++) beyond.Add(MallTown.Grow(w, new(x, Y - 1), ZoneType.Residential, 2));
        w.Prebuild(40);
        foreach (var b in on.Concat(beyond)) b.GarbageState.Garbage = 150;
        on[0].TaxPaid = 100_000;
        Feel(w, 0.3f);
        Morning(w);
        Assert.True(w.InProtest(on[0]) && !w.InProtest(beyond[0]));
        if (leaping) w.Traffic.BeginLeap(w.Clock.PhysicsSeconds);
        MallTown.RunTo(w, w.Clock.Day, 14);
        Assert.Equal(0, beyond.Sum(b => b.GarbageState.Garbage));
        Assert.Equal(8 * 150, on.Sum(b => b.GarbageState.Garbage));
    }
}
