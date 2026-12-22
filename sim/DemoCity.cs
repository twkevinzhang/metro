namespace OpenCity.Sim;

/// <summary>A ready-made town: grid of arterials and streets east of the highway, mixed zoning and utilities.</summary>
public static class DemoCity
{
    /// <summary>Column of the first street: the entrance leaves room for the widest interchange between it and the highway.</summary>
    public const int WestX = 24;

    public static SimWorld Create(int seed, int size = 40, int warmupDays = 0)
    {
        var w = SimWorld.CreateNew(seed);
        w.Budget.Money = 10_000_000;
        var y0 = Grid.Size / 2 - size / 2;
        const int x0 = WestX;
        for (var k = 0; k <= size; k += 5)
        {
            var lanes = k % 10 == 0 ? (byte)4 : (byte)2;
            if (k == size / 2) lanes = 6;
            w.PlaceRoad(new(x0, y0 + k), new(x0 + size, y0 + k), lanes);
            w.PlaceRoad(new(x0 + k, y0), new(x0 + k, y0 + size), lanes);
        }
        w.PlaceRoad(new(SimWorld.StreetEndX, Grid.Size / 2), new(x0, Grid.Size / 2), 4);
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
            // houses on the edge of town, towers in the middle
            var edge = bi == 0 || bj == 0 || bi == size / 5 - 1 || bj == size / 5 - 1;
            Int2 from = new(x0 + bx + 1, y0 + by + 1), to = new(x0 + bx + 4, y0 + by + 4);
            // warehouses on the blocks by the highway, factories further in
            if (zone == ZoneType.Industrial) w.PaintIndustry(from, to, bi <= 1 ? IndustryKind.Logistics : IndustryKind.Manufacturing);
            else w.PaintZone(from, to, zone, low: edge && zone == ZoneType.Residential);
            // every neighbourhood keeps a corner for a small shop
            if (zone == ZoneType.Residential) w.PaintZone(to, to, ZoneType.Commercial, low: true);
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
        if (size >= 40)
        {
            // schools and parks for the west half only: the east is left for the player to serve
            w.PlaceUtility(new(x0 + 6, y0 + 6), BuildingKind.ElementarySchool);
            w.PlaceUtility(new(x0 + 11, y0 + 21), BuildingKind.ElementarySchool);
            w.PlaceUtility(new(x0 + 16, y0 + 11), BuildingKind.HighSchool);
            w.PlaceUtility(new(x0 + 11, y0 + 16), BuildingKind.University);
            w.PlaceUtility(new(x0 + 16, y0 + 21), BuildingKind.LargePark);
            w.PlaceUtility(new(x0 + 6, y0 + 16), BuildingKind.SmallPark);
            w.PlaceUtility(new(x0 + 9, y0 + 29), BuildingKind.SmallPark);
            w.PlaceUtility(new(x0 + 21, y0 + 9), BuildingKind.SmallPark);
            w.PlaceUtility(new(x0 + 14, y0 + 19), BuildingKind.Playground);
            w.PlaceUtility(new(x0 + 13, y0 + 26), BuildingKind.SportsPark);
            w.PlaceUtility(new(x0 + 1, y0 + 26), BuildingKind.AmusementPark);
            w.PlaceUtility(new(x0 + 13, y0 + 13), BuildingKind.PoliceStation);
            w.PlaceUtility(new(x0 + 8, y0 + 23), BuildingKind.FireStation);
            w.PlaceUtility(new(x0 + 16, y0 + 8), BuildingKind.Clinic);
        }
        if (size >= 40)
        {
            // two bus lines along the main avenues, sharing one stop, with bus lanes on the six-lane roads
            int mid = size / 2, xm = x0 + mid, ym = y0 + mid;
            Int2[] eastWest = [new(x0 + 2, ym), new(x0 + 12, ym), new(xm + 2, ym), new(xm + 12, ym), new(x0 + size - 3, ym)];
            Int2[] northSouth = [new(xm, y0 + 3), new(xm, y0 + 13), new(xm + 2, ym), new(xm, ym + 7), new(xm, y0 + size - 3)];
            foreach (var s in eastWest.Concat(northSouth).Distinct()) w.ToggleBusStop(s);
            w.PlaceUtility(new(x0 + 26, ym + 1), BuildingKind.BusDepot);
            w.CreateBusLine(eastWest, false);
            w.CreateBusLine(northSouth, false);
            foreach (var l in w.Buses.Lines) w.SetLineBuses(l.Id, 6);
            w.PaintBusLane(new(x0, ym), new(x0 + size, ym), true);
            w.PaintBusLane(new(xm, y0), new(xm, y0 + size), true);
        }
        if (size >= 40)
        {
            // one metro line cutting across the blocks, from the homes in the north-west to the factories in the south-east corner
            Int2[] metro = [new(x0 + 9, y0 + 9), new(x0 + 19, y0 + 19), new(x0 + 26, y0 + 26), new(x0 + 34, y0 + 34)];
            foreach (var s in metro) w.PlaceStation(s);
            w.CreateMetroLine(metro, false);
        }
        if (size >= 40 && w.HasWater)
        {
            // the main avenue carries on east over the river to a small waterfront district
            int ym = y0 + size / 2, xe = x0 + size, far = xe;
            for (var x = xe; x < Grid.Size - 8; x++)
                if (w.Water[Grid.Index(x, ym)]) far = x;
            if (far > xe)
            {
                w.PlaceRoad(new(xe, ym), new(far + 8, ym), 4);
                w.PlaceRoad(new(far + 8, ym - 6), new(far + 8, ym + 6), 2);
                w.PlaceRoad(new(far + 3, ym - 6), new(far + 8, ym - 6), 2);
                w.PlaceRoad(new(far + 3, ym + 6), new(far + 8, ym + 6), 2);
                w.PaintZone(new(far + 2, ym - 5), new(far + 7, ym - 1), ZoneType.Residential, low: true);
                w.PaintZone(new(far + 2, ym + 1), new(far + 7, ym + 5), ZoneType.Commercial, low: true);
                w.PaintZone(new(far + 7, ym - 5), new(far + 7, ym - 5), ZoneType.Commercial, low: true);
                w.PlaceUtility(new(far + 9, ym + 1), BuildingKind.PowerPlant);
                w.PlaceUtility(new(far + 9, ym + 3), BuildingKind.WaterPump);
                w.PlaceUtility(new(far + 9, ym - 3), BuildingKind.SewagePlant);
            }
        }
        w.Budget.Money = 150_000;
        w.Budget.DailyHistory.Clear();
        for (var i = 0; i < warmupDays * 72000; i++) w.Step();
        return w;
    }
}
