using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class TerrainTests
{
    private const int Day = 72000;
    private static readonly int Y = Grid.Size / 2;

    private static void Run(SimWorld w, int ticks)
    {
        for (var i = 0; i < ticks; i++) w.Step();
    }

    private static Int2 FirstWater(SimWorld w, int y)
    {
        for (var x = 0; x < Grid.Size; x++)
            if (w.Water[Grid.Index(x, y)]) return new Int2(x, y);
        throw new InvalidOperationException("no water on this row");
    }

    [Fact]
    public void NewMap_HasRiverFromTopToBottom_ClearOfTheHighway()
    {
        var w = SimWorld.CreateNew(5);
        for (var y = 0; y < Grid.Size; y++)
        {
            var wet = Enumerable.Range(0, Grid.Size).Count(x => w.Water[Grid.Index(x, y)]);
            Assert.InRange(wet, 3, 7);
            Assert.True(FirstWater(w, y).X > 40);
        }
        Assert.False(SimWorld.CreateEmpty(5).HasWater);
    }

    [Fact]
    public void Water_TakesNoZonesOrBuildings_ButRoadsBridgeItAtAPrice()
    {
        var w = SimWorld.CreateNew(5);
        var wet = FirstWater(w, Y);
        var dry = new Int2(wet.X - 6, Y);
        w.PaintZone(dry, wet, ZoneType.Residential);
        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(wet)]);
        Assert.Equal(ZoneType.Residential, w.Zones[Grid.Index(dry)]);
        Assert.False(w.PlaceUtility(wet, BuildingKind.PowerPlant));
        Assert.False(w.PlaceStation(wet));

        Assert.Equal(SimWorld.RoadCost(2) * SimWorld.BridgeCostFactor, w.QuoteRoad(wet, wet, 2));
        Assert.Equal(SimWorld.RoadCost(2), w.QuoteRoad(dry, dry, 2));
        Assert.True(w.PlaceRoad(dry, wet, 2));
        Assert.True(w.Roads.IsRoad(wet));
        Assert.True(w.HasWaterView(new Int2(wet.X - SimWorld.WaterViewRadius, Y)));
        Assert.False(w.HasWaterView(new Int2(wet.X - SimWorld.WaterViewRadius - 1, Y)));
    }

    [Fact]
    public void Highway_RunsEdgeToEdge_AndCannotBeChanged()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        var top = new Int2(SimWorld.HighwayX, 0);
        var bottom = new Int2(SimWorld.HighwayX, Grid.Size - 1);
        Assert.Equal(Grid.Index(top), w.OutsideCell);
        Assert.Equal(Grid.Index(bottom), w.OutsideCell2);
        var link = RoadNetwork.LinkId(Grid.Index(SimWorld.HighwayX, 20), (int)Dir4.S);
        Assert.Equal(RoadNetwork.HighwaySpeed, w.Roads.SpeedLimit(link));
        Assert.Equal(3, w.Roads.LanesForward(link));

        w.Bulldoze(top, bottom);
        w.PlaceRoad(top, bottom, 2);
        Assert.All(Enumerable.Range(0, Grid.Size), y => Assert.Equal(6, w.Roads.Lanes[Grid.Index(SimWorld.HighwayX, y)]));
        Assert.False(w.ToggleOneWay(new Int2(SimWorld.HighwayX, 20)));
        Assert.False(w.ToggleBusStop(new Int2(SimWorld.HighwayX, 20)));
        // a street may cross it, not hug it
        Assert.False(w.PlaceRoad(new(SimWorld.HighwayX + 1, 20), new(SimWorld.HighwayX + 1, 40), 2));
        Assert.True(w.PlaceRoad(new(SimWorld.HighwayX - 4, 30), new(SimWorld.HighwayX + 6, 30), 2));
        Assert.Equal(6, w.Roads.Lanes[Grid.Index(SimWorld.HighwayX, 30)]);
    }

    [Fact]
    public void TheCityStartsAtTheWestEdge()
    {
        var w = SimWorld.CreateNew(5);
        Assert.Equal(13, SimWorld.StreetEndX);
        Assert.True(w.Roads.IsRoad(new Int2(13, Y)));
        Assert.False(w.Roads.IsRoad(new Int2(14, Y)));

        var town = DemoCity.Create(3);
        Assert.Equal(14, town.Buildings.Where(b => b is not null).Min(b => b!.Cell.X) - 1);
        Assert.Equal(8, town.Buildings.Count(b => b is { Kind: BuildingKind.PowerPlant, Cell.X: < 60 }));
        Assert.Contains(town.Buildings, b => b is { Kind: BuildingKind.PowerPlant, Cell.X: > 60 }); // the waterfront district over the bridge
        Assert.Contains(Enumerable.Range(0, Grid.CellCount), i => town.Water[i] && town.Roads.Lanes[i] > 0);
        Assert.All(town.Buildings.Where(b => b is not null), b => Assert.True(b!.AccessCell >= 0, $"{b.Kind} at {b.Cell}"));
    }

    [Fact]
    public void Highway_CarriesThroughTraffic_ThatCostsTheCityNothing()
    {
        var w = SimWorld.CreateNew(5);
        var before = w.Budget.Money;
        Run(w, Day / 2 + 3000); // into the afternoon
        Assert.True(w.ThroughToday > 500, $"through={w.ThroughToday}");
        Assert.True(w.Traffic.Count > 20, $"on the road={w.Traffic.Count}");
        Assert.Equal(0, w.Population);
        Run(w, Day);
        // only the short street into town is the city's to maintain
        Assert.InRange(before - w.Budget.Money, 1, 200);
    }

    [Fact]
    public void Zones_NextToTheHighway_StayEmpty()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        w.PlaceRoad(new(SimWorld.HighwayX + 1, 40), new(SimWorld.HighwayX + 8, 40), 2);
        w.PlaceUtility(new(SimWorld.HighwayX + 3, 41), BuildingKind.PowerPlant);
        w.PlaceUtility(new(SimWorld.HighwayX + 5, 41), BuildingKind.WaterPump);
        w.PaintZone(new(SimWorld.HighwayX + 1, 50), new(SimWorld.HighwayX + 1, 60), ZoneType.Residential);
        w.PaintZone(new(SimWorld.HighwayX + 2, 39), new(SimWorld.HighwayX + 7, 39), ZoneType.Residential);
        w.Prebuild(400);
        Assert.Null(w.BuildingOn(new Int2(SimWorld.HighwayX + 1, 55)));
        Assert.NotNull(w.BuildingOn(new Int2(SimWorld.HighwayX + 4, 39)));
    }

    [Fact]
    public void Save_RoundTripsTerrainHighwayAndDensity()
    {
        var w = DemoCity.Create(3);
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var l = SaveGame.Load(ms);
        Assert.Equal(w.Water, l.Water);
        Assert.Equal(w.LowDensity, l.LowDensity);
        Assert.Equal(w.Roads.Highway, l.Roads.Highway);
        Assert.Equal((w.OutsideCell, w.OutsideCell2), (l.OutsideCell, l.OutsideCell2));
        Assert.True(l.HasWater);
        Assert.Contains(true, l.LowDensity);
    }

    [Fact]
    public void Bend_IsDrivenAsAQuarterCircle()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        // east along y=50, then south down x=60
        w.PlaceRoad(new(50, 50), new(60, 50), 2);
        w.PlaceRoad(new(60, 50), new(60, 60), 2);
        Assert.True(w.Roads.IsBend(Grid.Index(60, 50), out _, out _));
        Assert.False(w.Roads.IsBend(Grid.Index(55, 50), out _, out _));

        w.Traffic.Spawn(Grid.Index(50, 50), Grid.Index(60, 60), -1, SimWorld.KindCar, 0);
        var views = new List<VehicleView>();
        var corner = new Int2(60, 50);
        float cx = (corner.X + 0.5f) * Grid.CellMeters, cz = (corner.Y + 0.5f) * Grid.CellMeters;
        var turning = 0;
        float lastHeading = 0;
        while (w.Traffic.PendingCount > 0) w.Step();
        for (var i = 0; i < 3000 && w.Traffic.Count > 0; i++)
        {
            w.Step();
            w.Traffic.Snapshot(views);
            if (views.Count == 0) break;
            var v = views[0];
            Assert.True(Math.Abs(v.Heading - lastHeading) < 0.35f, "it steers through, it never snaps round");
            lastHeading = v.Heading;
            if (Math.Abs(v.X - cx) >= 12 || Math.Abs(v.Z - cz) >= 12) continue;
            // inside the corner cell: on the arc around its south-west corner, 12 m + lane offset out... right turn = inside lane
            var r = MathF.Sqrt((v.X - (cx - 12)) * (v.X - (cx - 12)) + (v.Z - (cz + 12)) * (v.Z - (cz + 12)));
            Assert.InRange(r, 12 - 1.75f - 1, 12 - 1.75f + 1);
            if (v.Heading is > 0.1f and < 1.47f) turning++;
        }
        Assert.True(turning > 3, $"samples mid-turn={turning}");
        Assert.InRange(lastHeading, MathF.PI / 2 - 0.05f, MathF.PI / 2 + 0.05f);
    }

    [Fact]
    public void BusLine_ReportsAverageLoad_NoHigherThanPeak()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(600);
        Run(w, Day * 2);
        var line = w.Buses.Lines[0];
        Assert.True(line.AvgLoadYesterday > 0);
        Assert.True(line.AvgLoadYesterday <= line.PeakLoadYesterday);
    }
}
