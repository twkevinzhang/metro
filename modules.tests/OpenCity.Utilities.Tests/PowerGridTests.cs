namespace OpenCity.Sim.Tests;

/// <summary>A map with nothing on it but roads, plants and what they supply.</summary>
internal sealed class FakeTown : IBuildings
{
    public readonly RoadNetwork Roads = new();
    public readonly int[] At = new int[Grid.CellCount];
    public readonly List<UtilityState?> States = [];
    public readonly PowerGrid Grids = new();
    private readonly List<(Lot Lot, byte Level, bool Abandoned)> _all = [];

    public FakeTown() => Array.Fill(At, -1);

    public FakeTown Road(int y, int fromX, int toX)
    {
        for (var x = fromX; x <= toX; x++) Roads.Set(Grid.Index(x, y), 2);
        return this;
    }

    public int Put(int x, int y, BuildingKind kind, int size = 2, byte level = 1, IndustryKind industry = IndustryKind.None, bool abandoned = false)
    {
        var id = _all.Count;
        var zone = kind != BuildingKind.Zoned ? ZoneType.None : industry != IndustryKind.None ? ZoneType.Industrial : ZoneType.Residential;
        _all.Add((new Lot(id, 0, new(x, y), size, kind, zone, industry, false, -1), level, abandoned));
        States.Add(new UtilityState());
        for (var dy = 0; dy < size; dy++)
        for (var dx = 0; dx < size; dx++) At[Grid.Index(x + dx, y + dy)] = id;
        return id;
    }

    /// <summary>A firm that takes 4 units a level.</summary>
    public int Firm(int x, int y, byte level) => Put(x, y, BuildingKind.Zoned, 1, level, IndustryKind.Electronics);

    public void Clear(int id)
    {
        for (var i = 0; i < At.Length; i++) if (At[i] == id) At[i] = -1;
        States[id] = null;
    }

    public PowerGrid Supply()
    {
        Grids.Recompute(Roads, this, States, At);
        return Grids;
    }

    public int Count => _all.Count;
    public bool Exists(int id) => id >= 0 && id < States.Count && States[id] is not null;
    public Lot Lot(int id) => _all[id].Lot;
    public byte Level(int id) => _all[id].Level;
    public int Occupants(int id) => 0;
    public int Capacity(int id) => 0;
    public bool Abandoned(int id) => _all[id].Abandoned;
    public bool HasUtilities(int id) => States[id] is { Powered: true, Watered: true };
}

public class PowerGridTests
{
    private const int Y = 50;

    [Fact]
    public void EachPlant_SuppliesItsOwn_AndTheRoadsCarryIt()
    {
        var t = new FakeTown().Road(Y, 20, 40);
        var plant = t.Put(20, Y + 1, BuildingKind.PowerPlant);
        var home = t.Put(30, Y - 1, BuildingKind.Zoned, 1);
        var g = t.Supply();
        Assert.Equal((true, false, false), (t.States[home]!.Powered, t.States[home]!.Watered, t.States[home]!.Sewered));
        Assert.True(t.States[plant]!.Powered);
        Assert.Equal((399, 0, 0), (g.PowerSpare, g.WaterSpare, g.SewerSpare));
        Assert.True(g.PowerReaches(Grid.Index(40, Y)));
        Assert.False(g.WaterReaches(Grid.Index(40, Y)));

        t.Put(24, Y + 1, BuildingKind.WaterPump);
        t.Put(28, Y + 1, BuildingKind.SewagePlant);
        t.Supply();
        Assert.Equal((true, true, true), (t.States[home]!.Powered, t.States[home]!.Watered, t.States[home]!.Sewered));
        Assert.Equal((399, 399, 399), (g.PowerSpare, g.WaterSpare, g.SewerSpare));
    }

    [Fact]
    public void WhenPowerRunsShort_TheNearestAreServedFirst()
    {
        // two plants at the west end of one road: 800 units, for 70 firms of 12
        var t = new FakeTown().Road(Y, 20, 100);
        t.Put(20, Y + 1, BuildingKind.PowerPlant);
        t.Put(22, Y + 1, BuildingKind.PowerPlant);
        var firms = Enumerable.Range(0, 70).Select(i => t.Firm(99 - i, Y - 1, 3)).ToArray(); // the farthest has the lowest number
        var g = t.Supply();
        Assert.Equal(66, firms.Count(f => t.States[f]!.Powered)); // 66 × 12 = 792
        Assert.Equal(8, g.PowerSpare);
        Assert.All(firms[..4], f => Assert.False(t.States[f]!.Powered));
        Assert.All(firms[4..], f => Assert.True(t.States[f]!.Powered));
    }

    [Fact]
    public void WhatIsTooMuchForOne_IsLeftForASmallerOneFartherOn()
    {
        var t = new FakeTown().Road(Y, 20, 100);
        t.Put(20, Y + 1, BuildingKind.PowerPlant);
        for (var i = 0; i < 33; i++) t.Firm(24 + i, Y - 1, 3); // 396 of 400
        var big = t.Firm(60, Y - 1, 2);
        var small = t.Firm(70, Y - 1, 1);
        var last = t.Firm(80, Y - 1, 1);
        Assert.Equal(0, t.Supply().PowerSpare);
        Assert.Equal((false, true, false), (t.States[big]!.Powered, t.States[small]!.Powered, t.States[last]!.Powered));
    }

    [Fact]
    public void BeyondAGapInTheRoad_ItIsDark()
    {
        var t = new FakeTown().Road(Y, 20, 40);
        t.Put(20, Y + 1, BuildingKind.PowerPlant);
        int near = t.Firm(25, Y - 1, 1), far = t.Firm(38, Y - 1, 1);
        t.Supply();
        Assert.True(t.States[near]!.Powered && t.States[far]!.Powered);

        t.Roads.Set(Grid.Index(30, Y), 0);
        var g = t.Supply();
        Assert.Equal((true, false), (t.States[near]!.Powered, t.States[far]!.Powered));
        Assert.Equal((true, false), (g.PowerReaches(Grid.Index(29, Y)), g.PowerReaches(Grid.Index(31, Y))));
        Assert.Equal(396, g.PowerSpare);
    }

    [Fact]
    public void WhenThePlantIsGone_NothingIsLeftOfItsSupply()
    {
        var t = new FakeTown().Road(Y, 20, 40);
        var plant = t.Put(20, Y + 1, BuildingKind.PowerPlant);
        var firm = t.Firm(25, Y - 1, 1);
        t.Supply();
        t.Clear(plant);
        var g = t.Supply();
        Assert.False(t.States[firm]!.Powered);
        Assert.False(g.PowerReaches(Grid.Index(25, Y)));
        Assert.Equal(0, g.PowerSpare);
    }

    [Fact]
    public void ADerelict_TakesNothing()
    {
        var t = new FakeTown().Road(Y, 20, 40);
        t.Put(20, Y + 1, BuildingKind.PowerPlant);
        var empty = t.Put(25, Y - 1, BuildingKind.Zoned, 1, 3, abandoned: true);
        Assert.Equal(400, t.Supply().PowerSpare);
        Assert.False(t.States[empty]!.Powered);
    }

    private static PowerGrid AllThree(out int road, bool sewage = true)
    {
        var t = new FakeTown().Road(Y, 20, 40);
        t.Put(20, Y + 1, BuildingKind.PowerPlant);
        t.Put(23, Y + 1, BuildingKind.WaterPump);
        if (sewage) t.Put(26, Y + 1, BuildingKind.SewagePlant);
        road = Grid.Index(40, Y);
        return t.Supply();
    }

    [Fact]
    public void ANewBuilding_TakesItsShare_AndAnUpgradeMore()
    {
        var g = AllThree(out var road);
        Assert.True(g.CanServe(Doors.Street(road), 400));
        Assert.False(g.CanServe(Doors.Street(road), 401));
        Assert.False(g.CanServe(Doors.Street(Grid.Index(60, Y)), 1));
        var b = new UtilityState();
        g.Connect(b, Doors.Street(road), 4);
        Assert.Equal((true, true, true), (b.Powered, b.Watered, b.Sewered));
        Assert.Equal((396, 396, 396), (g.PowerSpare, g.WaterSpare, g.SewerSpare));
        g.Reserve(4);
        Assert.Equal((392, 392, 392), (g.PowerSpare, g.WaterSpare, g.SewerSpare));
    }

    [Fact]
    public void ANewBuilding_WithoutASewer_StandsAllTheSame()
    {
        var g = AllThree(out var road, sewage: false);
        var b = new UtilityState();
        g.Connect(b, Doors.Street(road), 4);
        Assert.Equal((true, true, false), (b.Powered, b.Watered, b.Sewered));
        Assert.Equal((396, 396, 0), (g.PowerSpare, g.WaterSpare, g.SewerSpare));
    }

    [Fact]
    public void WhoeverBuildsWithoutAsking_OverdrawsTheGrid()
    {
        var g = new PowerGrid();
        var b = new UtilityState();
        g.Connect(b, [], 4);
        Assert.Equal((true, true, false), (b.Powered, b.Watered, b.Sewered));
        Assert.Equal((-4, -4, 0), (g.PowerSpare, g.WaterSpare, g.SewerSpare));
    }

    [Fact]
    public void Lacks_NamesWhatIsMissingForMore()
    {
        var g = AllThree(out _);
        var all = new UtilityState { Powered = true, Watered = true, Sewered = true };
        Assert.Equal(UpgradeNeed.None, g.Lacks(all, 400));
        Assert.Equal(UpgradeNeed.Power | UpgradeNeed.Water | UpgradeNeed.Sewage, g.Lacks(all, 401));
        Assert.Equal(UpgradeNeed.Sewage, g.Lacks(new UtilityState { Powered = true, Watered = true }, 1));
        Assert.Equal(UpgradeNeed.Power, g.Lacks(new UtilityState { Watered = true, Sewered = true }, 1));
    }

    [Fact]
    public void Load_GoesByLevelAndTrade()
    {
        Assert.Equal((1, 2, 1, 4, 2), (UtilitySpecs.LoadPerLevel(ZoneType.Residential, IndustryKind.None), UtilitySpecs.LoadPerLevel(ZoneType.Industrial, IndustryKind.None),
            UtilitySpecs.LoadPerLevel(ZoneType.Industrial, IndustryKind.Logistics), UtilitySpecs.LoadPerLevel(ZoneType.Industrial, IndustryKind.Electronics),
            UtilitySpecs.LoadPerLevel(ZoneType.Industrial, IndustryKind.Headquarters)));
        Assert.Equal(12, UtilitySpecs.Load(BuildingKind.Zoned, ZoneType.Industrial, IndustryKind.Electronics, 3, abandoned: false));
        Assert.Equal(0, UtilitySpecs.Load(BuildingKind.Zoned, ZoneType.Industrial, IndustryKind.Electronics, 3, abandoned: true));
        Assert.Equal(0, UtilitySpecs.Load(BuildingKind.Clinic, ZoneType.None, IndustryKind.None, 1, abandoned: false));
    }

    [Fact]
    public void Services_AreSuppliedByTheRoad_AndTakeNothing()
    {
        var t = new FakeTown().Road(Y, 20, 40).Road(Y + 20, 20, 40);
        t.Put(20, Y + 1, BuildingKind.PowerPlant);
        t.Put(24, Y + 1, BuildingKind.WaterPump);
        int clinic = t.Put(30, Y + 1, BuildingKind.Clinic), apart = t.Put(30, Y + 21, BuildingKind.Clinic);
        var g = t.Supply();
        Assert.Equal((true, false), (t.HasUtilities(clinic), t.HasUtilities(apart)));
        Assert.Equal((400, 400), (g.PowerSpare, g.WaterSpare));
    }

    [Fact]
    public void ASewagePlant_StandsStillWithoutPowerOrWater()
    {
        var t = new FakeTown().Road(Y, 20, 40);
        var home = t.Put(36, Y - 1, BuildingKind.Zoned, 1);
        t.Put(20, Y + 1, BuildingKind.SewagePlant);
        var plant = t.Put(24, Y + 1, BuildingKind.PowerPlant);
        t.Put(28, Y + 1, BuildingKind.WaterPump);
        t.Supply();
        Assert.True(t.States[home]!.Sewered);
        t.Clear(plant);
        Assert.Equal(0, t.Supply().SewerSpare);
        // the waterworks go on without power
        Assert.Equal((false, true, false), (t.States[home]!.Powered, t.States[home]!.Watered, t.States[home]!.Sewered));
    }

    [Fact]
    public void AParkAwayFromEveryRoad_HangsOnTheNearest()
    {
        var t = new FakeTown().Road(Y, 20, 40).Road(Y + 30, 20, 40);
        t.Put(20, Y + 1, BuildingKind.PowerPlant);
        t.Put(24, Y + 1, BuildingKind.WaterPump);
        int near = t.Put(30, Y + 5, BuildingKind.SmallPark, 1), other = t.Put(30, Y + 25, BuildingKind.LargePark);
        t.Supply();
        Assert.Equal((true, false), (t.HasUtilities(near), t.HasUtilities(other)));
    }
}
