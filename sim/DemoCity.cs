namespace OpenCity.Sim;

/// <summary>A ready-made town: grid of arterials and streets east of the highway, mixed zoning and utilities.</summary>
public static class DemoCity
{
    public static SimWorld Create(int seed, int size = 40, int warmupDays = 0)
    {
        var w = SimWorld.CreateNew(seed);
        w.Budget.Money = 10_000_000;
        var y0 = Grid.Size / 2 - size / 2;
        const int x0 = 28;
        for (var k = 0; k <= size; k += 5)
        {
            var lanes = k % 10 == 0 ? (byte)4 : (byte)2;
            if (k == size / 2) lanes = 6;
            w.PlaceRoad(new(x0, y0 + k), new(x0 + size, y0 + k), lanes);
            w.PlaceRoad(new(x0 + k, y0), new(x0 + k, y0 + size), lanes);
        }
        w.PlaceRoad(new(27, Grid.Size / 2), new(x0, Grid.Size / 2), 4);
        for (var by = 0; by < size; by += 5)
        for (var bx = 0; bx < size; bx += 5)
        {
            var bi = bx / 5;
            var bj = by / 5;
            var zone = ((bi + 2 * bj) % 4) switch
            {
                0 or 2 => ZoneType.Residential,
                1 => ZoneType.Commercial,
                _ => ZoneType.Industrial,
            };
            if (bi >= size / 5 - 2 && bj >= size / 5 - 2) zone = ZoneType.Industrial;
            w.PaintZone(new(x0 + bx + 1, y0 + by + 1), new(x0 + bx + 4, y0 + by + 4), zone);
        }
        for (var k = 0; k < size; k += 10)
        {
            w.PlaceUtility(new(x0 + k + 1, y0 + 1), BuildingKind.PowerPlant);
            w.PlaceUtility(new(x0 + k + 3, y0 + 1), BuildingKind.WaterPump);
            w.PlaceUtility(new(x0 + k + 1, y0 + size - 3), BuildingKind.PowerPlant);
            w.PlaceUtility(new(x0 + k + 3, y0 + size - 3), BuildingKind.WaterPump);
            w.PlaceUtility(new(x0 + k + 1, y0 + 3), BuildingKind.SewagePlant);
            w.PlaceUtility(new(x0 + k + 3, y0 + 3), BuildingKind.GarbageDump);
            w.PlaceUtility(new(x0 + k + 6, y0 + size - 3), BuildingKind.SewagePlant);
        }
        w.Budget.Money = 150_000;
        w.Budget.DailyHistory.Clear();
        for (var i = 0; i < warmupDays * 72000; i++) w.Step();
        return w;
    }
}
