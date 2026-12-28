using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class MetroTests
{
    [Fact]
    public void Connect_RequiresTwoStations_AndCharges()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 5_000_000;
        w.StreetBy(new(10, 10), new(30, 10));
        Assert.True(w.PlaceStation(new(10, 10)));
        Assert.False(w.ConnectMetro(new(10, 10), new(30, 10)));
        Assert.True(w.PlaceStation(new(30, 10)));
        var before = w.Budget.Money;
        Assert.True(w.ConnectMetro(new(10, 10), new(30, 10)));
        Assert.Equal(before - 20 * MetroNetwork.LineCostPerCell - MetroNetwork.DefaultTrains * MetroNetwork.TrainCost, w.Budget.Money);
        Assert.False(w.ConnectMetro(new(30, 10), new(10, 10)));
    }

    [Fact]
    public void Commuters_TakeMetro_WhenDrivingIsALongDetour()
    {
        // homes on row y, jobs on row y+10: neighbours by metro, a 5 km detour by road
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(150, y), 2);
        w.PlaceRoad(new(150, y), new(150, y + 10), 2);
        w.PlaceRoad(new(30, y + 10), new(150, y + 10), 2);
        w.PlaceUtility(new(45, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(47, y + 1), BuildingKind.WaterPump);
        w.PaintZone(new(32, y - 1), new(40, y - 1), ZoneType.Residential);
        w.PaintZone(new(32, y + 11), new(40, y + 11), ZoneType.Industrial);
        w.PlaceStation(new(36, y + 1));
        w.PlaceStation(new(36, y + 9));
        w.ConnectMetro(new(36, y + 1), new(36, y + 9));
        for (var i = 0; i < 72000 * 2; i++) w.Step();
        Assert.True(w.Metro.RidersYesterday > 0, "nobody rode the metro");
    }

    [Fact]
    public void CarOwners_Drive_WhenRoadIsShortAndClear()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(60, y), 2);
        w.PlaceUtility(new(45, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(47, y + 1), BuildingKind.WaterPump);
        w.PaintZone(new(30, y - 1), new(34, y - 1), ZoneType.Residential);
        w.PaintZone(new(36, y - 1), new(40, y - 1), ZoneType.Industrial);
        w.PlaceStation(new(31, y + 1));
        w.PlaceStation(new(39, y + 1));
        w.ConnectMetro(new(31, y + 1), new(39, y + 1));
        for (var i = 0; i < 72000 * 2; i++) w.Step();
        // most owners drive; one whose home happens to sit by a station may find the train as quick
        Assert.True(w.Employed > 0);
        var owners = Enumerable.Range(0, w.People.Capacity).Where(r => w.People.Alive[r] && w.People.Job[r] >= 0 && !Residents.CarFree(r)).ToList();
        Assert.True(owners.Count(r => w.People.Ride[r] == ShopMode.Metro) * 2 < owners.Count, "most car owners took the train");
    }

    [Fact]
    public void CarOwners_RememberABadDrive_AndRideUntilItFades()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(70, y), 2);
        w.PlaceUtility(new(45, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(47, y + 1), BuildingKind.WaterPump);
        w.PaintZone(new(35, y - 1), new(39, y - 1), ZoneType.Residential);
        w.PaintIndustry(new(57, y - 1), new(61, y - 1), IndustryKind.Manufacturing);
        // the stations are a long walk away, so on a clear road the car is quicker
        w.StreetBy(new(37, y + 6), new(59, y + 6));
        foreach (var x in new[] { 38, 60 }) w.PlaceRoad(new(x, y), new(x, y + 7), 2);
        w.PlaceStation(new(37, y + 6));
        w.PlaceStation(new(59, y + 6));
        Assert.True(w.ConnectMetro(new(37, y + 6), new(59, y + 6)));
        void Days(int n) { for (var i = 0; i < 72000 * n; i++) w.Step(); }
        Days(3);
        var p = w.People;
        var drivers = Enumerable.Range(0, p.Capacity).Where(r => p.Alive[r] && p.Home[r] >= 0 && p.Job[r] >= 0 && p.LastDrive[r] > 0).ToList();
        Assert.NotEmpty(drivers);
        Assert.All(drivers, r => Assert.InRange(p.LastDrive[r], 0.1f, Specs.CommuteFailMinutes));
        var before = w.Metro.RidersYesterday;

        foreach (var r in drivers) p.LastDrive[r] = Specs.CommuteFailMinutes;
        // the memory is part of the city: it survives saving
        w = SimWorld.Restore(SaveGame.Capture(w));
        p = w.People;
        Days(1);
        // some of them may have been riding already
        Assert.True(w.Metro.RidersYesterday >= Math.Max(before + 1, drivers.Count), $"{before} before, {w.Metro.RidersYesterday} after {drivers.Count} bad drives");
        Assert.Contains(Enumerable.Range(0, p.Capacity), r => p.Alive[r] && p.LastDrive[r] > 0 && p.LastDrive[r] < Specs.CommuteFailMinutes);
    }

    [Fact]
    public void LosingTheJob_ForgetsTheDriveToIt()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(70, y), 2);
        w.PlaceUtility(new(45, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(47, y + 1), BuildingKind.WaterPump);
        w.PaintZone(new(35, y - 1), new(39, y - 1), ZoneType.Residential);
        w.PaintIndustry(new(57, y - 1), new(61, y - 1), IndustryKind.Manufacturing);
        for (var i = 0; i < 72000 * 3 + 3000 * 6; i++) w.Step(); // noon
        var p = w.People;
        var drivers = Enumerable.Range(0, p.Capacity).Where(r => p.Alive[r] && p.Home[r] >= 0 && p.State[r] == ResidentState.Work && p.LastDrive[r] > 0).ToList();
        Assert.NotEmpty(drivers);
        w.Bulldoze(new(57, y - 1), new(61, y - 1));
        Assert.All(drivers.Where(r => p.Alive[r]), r => Assert.Equal(0f, p.LastDrive[r]));
        // there is no workplace to drive home from; that is not a bad drive
        for (var i = 0; i < 3000 * 11; i++)
        {
            w.Step();
            foreach (var r in drivers) if (p.Alive[r] && p.Job[r] == Residents.Outside) p.Job[r] = Residents.None; // nobody out of town hires them
        }
        Assert.Contains(drivers, r => p.Alive[r]);
        Assert.All(drivers.Where(r => p.Alive[r]), r => Assert.NotEqual(Specs.CommuteFailMinutes, p.LastDrive[r]));
    }

    [Fact]
    public void BulldozeStation_RemovesLines()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 5_000_000;
        w.StreetBy(new(10, 10), new(20, 10));
        w.PlaceStation(new(10, 10));
        w.PlaceStation(new(20, 10));
        w.ConnectMetro(new(10, 10), new(20, 10));
        w.Bulldoze(new(10, 10), new(10, 10));
        Assert.Empty(w.Metro.Lines);
    }

    [Fact]
    public void SaveLoad_KeepsLines()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 5_000_000;
        w.StreetBy(new(10, 10), new(20, 10));
        w.PlaceStation(new(10, 10));
        w.PlaceStation(new(20, 10));
        w.ConnectMetro(new(10, 10), new(20, 10));
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var l = SaveGame.Load(ms);
        Assert.Single(l.Metro.Lines);
    }
}
