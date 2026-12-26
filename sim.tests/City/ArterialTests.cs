using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

/// <summary>Priority for a street at its lights, as the player gives it and takes it away.</summary>
public class ArterialTests
{
    private const int Y = 40, EastWest = 1, NorthSouth = 2;
    private static readonly int[] Across = [44, 50, 56, 62];
    private static Int2 At(int x, int y = Y) => new(x, y);
    private static int Cell(int x, int y = Y) => Grid.Index(x, y);

    /// <summary>A street from west to east with four others across it.</summary>
    private static SimWorld Street(byte across = 2)
    {
        var w = SimWorld.CreateNew(5);
        Array.Clear(w.Water);
        w.Budget.Money = 1_000_000;
        w.Traffic.FixedSignals = true;
        Assert.True(w.PlaceRoad(At(38), At(70), 2));
        foreach (var x in Across)
        {
            Assert.True(w.PlaceRoad(At(x, Y - 6), At(x, Y - 1), across));
            Assert.True(w.PlaceRoad(At(x, Y + 1), At(x, Y + 6), across));
        }
        return w;
    }

    private static int[] Set(SimWorld w) => [.. Across.Select(x => (int)w.Roads.Arterial[Cell(x)])];

    private static bool[] Lights(SimWorld w) => [.. Enumerable.Range(0, 400).SelectMany(k => Across.Select(x => w.Traffic.NextGreen(Cell(x), 0, k / 10.0) == k / 10.0))];

    [Fact]
    public void DraggingOverThreeLightsCosts1500_AndAgainTakesThemOff()
    {
        var w = Street();
        var money = w.Budget.Money;
        var plan = w.PlanArterial(At(42), At(58));
        Assert.Equal((0, true, 1_500, Obstacle.None), (plan.Axis, plan.On, plan.Cost, plan.Why));
        Assert.True(w.SetArterial(At(42), At(58)));
        Assert.Equal([EastWest, EastWest, EastWest, 0], Set(w));
        Assert.Equal(money - 1_500, w.Budget.Money);
        // from between the junctions, all of which have it
        Assert.Equal((false, 0), (w.PlanArterial(At(42), At(58)).On, w.PlanArterial(At(42), At(58)).Cost));
        Assert.True(w.SetArterial(At(42), At(58)));
        Assert.Equal([0, 0, 0, 0], Set(w));
        Assert.Equal(money - 1_500, w.Budget.Money);
    }

    [Fact]
    public void AlreadySetJunctionsAreNotPaidForTwice()
    {
        var w = Street();
        Assert.True(w.SetArterial(At(50), At(56)));
        var money = w.Budget.Money;
        Assert.True(w.SetArterial(At(40), At(66)));
        Assert.Equal([EastWest, EastWest, EastWest, EastWest], Set(w));
        Assert.Equal(money - 1_000, w.Budget.Money);
        // from one that has it: only what the drag passes loses it, even by a city without money
        w.Budget.Money = -100;
        Assert.True(w.SetArterial(At(56), At(66)));
        Assert.Equal([EastWest, EastWest, 0, 0], Set(w));
        Assert.Equal(-100, w.Budget.Money);
    }

    [Fact]
    public void AClickIsAboutTheWiderStreet_OrTheOneThatHasIt()
    {
        var w = Street(across: 4);
        Assert.True(w.SetArterial(At(44), At(44)));
        Assert.Equal(NorthSouth, w.Roads.Arterial[Cell(44)]);
        Assert.True(w.SetArterial(At(44), At(44)));
        Assert.True(w.SetArterial(At(42), At(46)));
        Assert.Equal(EastWest, w.Roads.Arterial[Cell(44)]);
        Assert.Equal((0, false), (w.PlanArterial(At(44), At(44)).Axis, w.PlanArterial(At(44), At(44)).On));
        Assert.Equal(0, Street().PlanArterial(At(44), At(44)).Axis);
        // the other street may have it too
        Assert.True(w.SetArterial(At(44, Y - 5), At(44, Y + 5)));
        Assert.Equal(EastWest | NorthSouth, w.Roads.Arterial[Cell(44)]);
    }

    [Fact]
    public void WhatStandsInTheWayIsSaid()
    {
        var w = Street();
        Assert.Equal(Obstacle.NoLights, w.PlanArterial(At(45), At(49)).Why);
        Assert.Equal(Obstacle.NoLights, w.PlanArterial(At(45, 20), At(49, 20)).Why);
        Assert.Equal(Obstacle.Edge, w.PlanArterial(At(-1), At(49)).Why);
        Assert.False(w.SetArterial(At(45), At(49)));
        Assert.False(w.SetArterial(At(42), At(58, Y + 3)));
        w.Budget.Money = 1_499;
        Assert.False(w.SetArterial(At(42), At(58)));
        Assert.Equal(1_499, w.Budget.Money);
        w.Budget.Money = 1_500;
        w.Traffic.FixedSignals = false;
        Assert.Equal(Obstacle.SignalsOff, w.PlanArterial(At(42), At(58)).Why);
        Assert.False(w.SetArterial(At(42), At(58)));
        Assert.Equal([0, 0, 0, 0], Set(w));
        Assert.Equal(1_500, w.Budget.Money);
    }

    [Theory]
    [InlineData(RoundaboutSize.Small)]
    [InlineData(RoundaboutSize.Large)]
    public void ARoundaboutTakesTheArterialAway(RoundaboutSize size)
    {
        var w = Street();
        Assert.True(w.SetArterial(At(40), At(66)));
        Assert.True(w.PlaceRoundabout(At(50), size));
        Assert.Equal([EastWest, 0, EastWest, EastWest], Set(w));
        Assert.True(w.Bulldoze(At(50), At(50)));
        Assert.True(w.Roads.HasLights(Cell(50)));
        Assert.Equal([EastWest, 0, EastWest, EastWest], Set(w));
        // a side street gone, and a junction itself
        Assert.True(w.Bulldoze(At(56, Y - 6), At(56, Y - 1)));
        Assert.True(w.Bulldoze(At(56, Y + 1), At(56, Y + 6)));
        Assert.Equal([EastWest, 0, 0, EastWest], Set(w));
        Assert.True(w.Bulldoze(At(62), At(62)));
        Assert.Equal([EastWest, 0, 0, 0], Set(w));
    }

    [Fact]
    public void HighwayJunctionsMayBeSet_UntilAnInterchangeTakesTheirPlace()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        w.Traffic.FixedSignals = true;
        Int2 entry = new(SimWorld.HighwayX, Grid.Size / 2);
        var plan = w.PlanArterial(entry + new Int2(0, -5), entry + new Int2(0, 5));
        Assert.Equal((1, SimWorld.ArterialCost, Obstacle.None), (plan.Axis, plan.Cost, plan.Why));
        Assert.Equal([Grid.Index(entry)], plan.Junctions);
        Assert.True(w.SetArterial(entry + new Int2(0, -5), entry + new Int2(0, 5)));
        Assert.Equal(NorthSouth, w.Roads.Arterial[Grid.Index(entry)]);
        Assert.True(w.PlaceInterchange(entry, InterchangeKind.Diamond));
        Assert.All(w.Roads.Arterial, a => Assert.Equal(0, a));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRampsOfAnInterchangeDoNotInheritIt(bool across)
    {
        var w = SimWorld.CreateNew(5);
        Array.Clear(w.Water);
        w.Budget.Money = 1_000_000;
        w.Traffic.FixedSignals = true;
        // a crossing, and another one where a ramp of the diamond comes down
        Int2 centre = new(60, 60), ramp = across ? new(60, 62) : new(62, 60);
        Int2 Along(Int2 c, int n) => c + (across ? new Int2(0, n) : new Int2(n, 0));
        Int2 Beside(Int2 c, int n) => c + (across ? new Int2(n, 0) : new Int2(0, n));
        Assert.True(w.PlaceRoad(Along(centre, -15), Along(centre, 15), 2));
        foreach (var c in new[] { centre, ramp })
        {
            Assert.True(w.PlaceRoad(Beside(c, -10), Beside(c, -1), 2));
            Assert.True(w.PlaceRoad(Beside(c, 1), Beside(c, 10), 2));
        }
        Assert.True(w.SetArterial(Along(centre, -5), Along(centre, 5)));
        Assert.True(w.SetArterial(Beside(ramp, -5), Beside(ramp, 5)));
        Assert.Equal(EastWest | NorthSouth, w.Roads.Arterial[Grid.Index(ramp)]);
        Assert.True(w.PlaceInterchange(centre, InterchangeKind.Diamond, across));
        Assert.True(w.Roads.HasLights(Grid.Index(ramp)));
        Assert.All(w.Roads.Arterial, a => Assert.Equal(0, a));
    }

    [Fact]
    public void ArterialsOutliveASave()
    {
        var w = Street();
        Assert.Null(SaveGame.Capture(w).Arterials);
        Assert.True(w.SetArterial(At(40), At(66)));
        Assert.True(w.SetArterial(At(50, Y - 5), At(50, Y + 5)));
        using var file = new MemoryStream();
        SaveGame.Save(w, file);
        file.Position = 0;
        var r = SaveGame.Load(file);
        r.Traffic.FixedSignals = true;
        Assert.Equal(w.Roads.Arterial, r.Roads.Arterial);
        Assert.Equal(Lights(w), Lights(r));

        var old = SaveGame.Capture(w);
        old.Arterials = null;
        Assert.All(SimWorld.Restore(old).Roads.Arterial, a => Assert.Equal(0, a));
        // off the map, below it, and where there are no lights
        old.Arterials = [Grid.CellCount * 4 + 1, -3, Cell(46) * 4 + 1, Cell(44) * 4 + 1];
        Assert.Equal([EastWest, 0, 0, 0], Set(SimWorld.Restore(old)));
        Assert.Equal(1, SimWorld.Restore(old).Roads.Arterial.Sum(a => a));
    }

    [Fact]
    public void SettingOneWhileTimeLeapsLosesNobody()
    {
        var w = Street();
        var ends = new List<bool>();
        w.Traffic.OnArrive = (_, failed, _) => ends.Add(failed);
        for (var i = 0; i < 80; i++) w.Traffic.Spawn(Cell(i % 2 == 0 ? 39 : 44, i % 2 == 0 ? Y : Y - 5), Cell(69), i + 1, VehicleKinds.Car, 0);
        w.BeginLeap();
        while (ends.Count < 10) w.Step();
        Assert.True(ends.Count < 80);
        Assert.True(w.SetArterial(At(40), At(66)));
        Assert.True(w.Leaping);
        for (var i = 0; i < 20_000 && ends.Count < 80; i++) w.Step();
        Assert.Equal(80, ends.Count);
        Assert.DoesNotContain(true, ends);
        Assert.True(w.Leaping);
    }
}
