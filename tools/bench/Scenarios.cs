using OpenCity.Sim;

/// <summary>Cities the bench runs: each one shows one stage of the industry → commuters → congestion chain.</summary>
internal static class Scenarios
{
    public static SimWorld Create(string name, int size) => name switch
    {
        "demo" => DemoCity.Create(42, size),
        "village" => Village(),
        "boom" => Boom(),
        "boom-large" => BoomLarge(),
        "boom-half" => BoomHalf(),
        "metro-good" or "metro-bad" => Boom(),
        "mall-station" or "mall-rival" => Boom(),
        "no-commerce" or "mall-none" => WithoutCommerce(Boom(), lowToo: name == "no-commerce"),
        "outside-good" or "outside-idle" => Works(),
        "outside-bad" => Dormitory(),
        "own-highway" => Boom(),
        "supply-small" => Village(),
        "supply-jam" or "supply-cut" => BoomLarge(),
        _ => throw new ArgumentException($"unknown scenario {name}"),
    };

    /// <summary>Days the boom town runs, and jams, before the metro scenarios build their line.</summary>
    public const int MetroAfterDays = 20;

    /// <summary>
    /// The gamble: a line of four stations and three trains, the first station in cash and the rest on bonds. The good one joins homes and factories and
    /// has feeder buses at both ends; the bad one has the same size and stands in empty fields.
    /// The treasury is set to a few days' profit, as for a player who has kept spending on the town.
    /// </summary>
    public static void BuildMetro(SimWorld w, bool good)
    {
        var y = Grid.Size / 2;
        Int2[] stations = good
            ? [new(34, y - 4), new(44, y + 4), new(77, y + 4), new(84, y - 4)]
            : [new(40, 20), new(58, 20), new(88, 20), new(106, 20)];
        w.Budget.Money = 90_000;
        // one poor day must not decide whether the bonds can be had at all
        w.Budget.LastIncome = Math.Max(w.Budget.LastIncome, 18_500);
        if (!good) w.PlaceRoad(stations[0] + new Int2(0, 1), stations[^1] + new Int2(0, 1), 2);
        foreach (var s in stations) Must(w.PlaceStation(s, bond: s != stations[0]), $"station {s}");
        Must(w.CreateMetroLine(stations, false, bond: true), "line");
        w.SetMetroTrains(w.Metro.Lines[^1].Id, 3, bond: true);
        // what the bonds no longer cover comes out of the purse
        if (w.Metro.Lines[^1].Trains < 3) w.SetMetroTrains(w.Metro.Lines[^1].Id, 3);
        Must(w.Metro.Lines[^1].Trains == 3, "third train");
        if (!good) return;
        // a ring through the parts of each district too far from a station to walk
        foreach (var feeder in new Int2[][]
        {
            [new(34, y - 5), new(41, y - 10), new(47, y - 5), new(47, y + 5), new(41, y + 10), new(31, y + 10), new(31, y + 5), new(31, y - 5)],
            [new(84, y - 5), new(76, y - 10), new(72, y - 5), new(72, y + 5), new(76, y + 10), new(86, y + 10), new(89, y + 5), new(89, y - 5)],
        })
        {
            foreach (var stop in feeder) Must(w.ToggleBusStop(stop), $"stop {stop}");
            Must(w.CreateBusLine(feeder, true), "feeder");
            w.SetLineBuses(w.Buses.Lines[^1].Id, 8);
        }

        void Must(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"{what} refused: income {w.Budget.LastIncome}, bonds owe {w.Budget.BondOutstanding}, room {w.Budget.BondRoom}");
        }
    }

    /// <summary>
    /// A line from the western district to the outside: one station, a portal and three trains, the station in cash and
    /// the rest on bonds. The same line for the town that lacks people and for the one that lacks jobs.
    /// </summary>
    public static void BuildOutsideMetro(SimWorld w)
    {
        var y = Grid.Size / 2;
        Int2 station = new(37, y + 1);
        w.Budget.Money = 60_000;
        Must(w.PlaceStation(station), "station");
        Must(w.CreateMetroLine([new(0, y + 1), station], false, bond: true), "line");
        w.SetMetroTrains(w.Metro.Lines[^1].Id, 3, bond: true);
        Must(w.Metro.Lines[^1].Trains == 3, "third train");

        void Must(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException($"{what} refused: income {w.Budget.LastIncome}, bonds owe {w.Budget.BondOutstanding}, room {w.Budget.BondRoom}");
        }
    }

    /// <summary>Two plots of sixteen cells for malls: one at a station among the homes, one out on the road east with no transit at all.</summary>
    public static readonly (Int2 From, Int2 To) StationPlot = (new(39, Grid.Size / 2 + 1), new(42, Grid.Size / 2 + 4)), EdgePlot = (new(106, Grid.Size / 2 + 1), new(109, Grid.Size / 2 + 4));

    public static void BuildStationMalls(SimWorld w)
    {
        Clear(w, StationPlot);
        w.PaintZone(StationPlot.From, StationPlot.To, ZoneType.Commercial);
    }

    public static void BuildEdgeMalls(SimWorld w)
    {
        var y = Grid.Size / 2;
        w.PlaceRoad(new(102, y), new(110, y), 2);
        w.PlaceRoad(new(105, y), new(105, y + 5), 2);
        w.PlaceRoad(new(110, y), new(110, y + 5), 2);
        w.PlaceRoad(new(105, y + 5), new(110, y + 5), 2);
        w.PaintZone(EdgePlot.From, EdgePlot.To, ZoneType.Commercial);
    }

    /// <summary>Three homes in ten are torn down and the land goes out of use.</summary>
    public static void LoseHomes(SimWorld w)
    {
        var homes = w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).Select(b => b!.Cell).ToList();
        for (var i = 0; i < homes.Count; i++)
            if (i % 10 < 3) Clear(w, (homes[i], homes[i]));
    }

    private static void Clear(SimWorld w, (Int2 From, Int2 To) plot)
    {
        w.Bulldoze(plot.From, plot.To);
        w.PaintZone(plot.From, plot.To, ZoneType.None);
    }

    private static SimWorld WithoutCommerce(SimWorld w, bool lowToo)
    {
        for (var i = 0; i < Grid.CellCount; i++)
            if (w.Zones[i] == ZoneType.Commercial && (lowToo || !w.LowDensity[i])) w.PaintZone(Grid.FromIndex(i), Grid.FromIndex(i), ZoneType.None);
        return w;
    }

    /// <summary>Every logistics block goes back to factories: the city has no logistics park.</summary>
    public static void WithoutParks(SimWorld w)
    {
        var cells = Enumerable.Range(0, Grid.CellCount).Where(i => w.Industry[i] == IndustryKind.Logistics).Select(Grid.FromIndex).ToList();
        foreach (var c in cells) w.PaintIndustry(c, c, IndustryKind.Manufacturing);
    }

    /// <summary>Cuts the street that joins the town to the highway, which is the only way out of the map for a town without gates of its own.</summary>
    public static void CutGates(SimWorld w)
    {
        var y = Grid.Size / 2;
        w.Bulldoze(new(SimWorld.StreetEndX, y), new(SimWorld.StreetEndX + 1, y));
    }

    /// <summary>A logistics block on the free ground nearest to a mall, beside a road and near enough the highway for firms to come; false when there is none.</summary>
    public static bool BuildParkNear(SimWorld w, Building mall, int blocks = 1)
    {
        var done = 0;
        var tried = new List<Int2>();
        var near = mall.Cell;
        var candidates = new List<(int Dist, Int2 At)>();
        for (var x = 12; x < Grid.Size - 5; x++)
        for (var y = 2; y < Grid.Size - 5; y++)
            if (Free(w, x, y)) candidates.Add((Math.Abs(x + 2 - near.X) + Math.Abs(y + 2 - near.Y), new(x, y)));
        foreach (var (_, at) in candidates.OrderBy(c => c.Dist))
        {
            if (tried.Any(t => Math.Abs(t.X - at.X) < 4 && Math.Abs(t.Y - at.Y) < 4)) continue;
            tried.Add(at);
            Int2 to = new(at.X + 3, at.Y + 3);
            w.PaintIndustry(at, to, IndustryKind.Logistics);
            var got = 0;
            foreach (var c in new[] { at, to, new Int2(at.X, to.Y), new Int2(to.X, at.Y) })
                if (w.Industry[Grid.Index(c)] == IndustryKind.Logistics) got++;
            if (got == 4 && ++done >= blocks) return true;
        }
        return done > 0;
    }

    private static bool Free(SimWorld w, int x, int y)
    {
        var touchesRoad = false;
        for (var dx = -1; dx <= 4; dx++)
        for (var dy = -1; dy <= 4; dy++)
        {
            Int2 c = new(x + dx, y + dy);
            if (!Grid.InBounds(c)) return false;
            var inside = dx is >= 0 and <= 3 && dy is >= 0 and <= 3;
            var road = w.Roads.IsRoad(c);
            if (inside && (road || w.Water[Grid.Index(c)])) return false;
            if (!inside && road && (dx is >= 0 and <= 3 || dy is >= 0 and <= 3)) touchesRoad = true;
        }
        return touchesRoad;
    }

    /// <summary>The way out of a jam that a city gets at the last stage: a highway of its own, in from the south to the street of the factories.</summary>
    public static void BuildOwnHighway(SimWorld w)
    {
        w.Budget.Money = Math.Max(w.Budget.Money, 2 * SimWorld.LastStageCost);
        Array.Fill(w.Milestones.Reached, w.Clock.Day + 1);
        Int2 edge = new(80, Grid.Size - 1), end = new(80, Grid.Size / 2 + 11);
        if (!w.PlaceHighway(edge, end)) throw new InvalidOperationException($"highway refused: {w.WhyNoHighway(edge, end)}");
    }

    /// <summary>Factories in the west and, across the fields, a quarter of the homes they need.</summary>
    private static SimWorld Works() => Lopsided(true);

    /// <summary>The other way round: homes in the west, and a quarter of the jobs they need.</summary>
    private static SimWorld Dormitory() => Lopsided(false);

    private static SimWorld Lopsided(bool works)
    {
        var w = Boom();
        w.Budget.Money = 50_000_000;
        var y = Grid.Size / 2;
        for (var by = -10; by < 10; by += 5)
        for (var bx = 0; bx < 20; bx += 5)
        {
            Repaint(28 + bx, y + by, works);
            Repaint(70 + bx, y + by, !works);
            // of the smaller side only the near quarter is left
            if (bx >= 10 || by >= 0) w.PaintZone(new(70 + bx + 1, y + by + 1), new(70 + bx + 4, y + by + 4), ZoneType.None);
        }
        w.Budget.Money = 150_000;
        return w;

        void Repaint(int x, int top, bool factories)
        {
            Int2 from = new(x + 1, top + 1), to = new(x + 4, top + 4);
            w.PaintZone(from, to, ZoneType.None);
            if (factories) w.PaintIndustry(from, to, IndustryKind.Manufacturing);
            else PaintHomes(w, from, to);
        }
    }

    /// <summary>A block of homes with a corner set aside for a small shop.</summary>
    private static void PaintHomes(SimWorld w, Int2 from, Int2 to)
    {
        w.PaintZone(from, to, ZoneType.Residential);
        w.PaintZone(to, to, ZoneType.Commercial, low: true);
    }

    /// <summary>Homes and shops on a street off the highway, and no industry at all.</summary>
    private static SimWorld Village()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.Money = 1_000_000;
        var y = Grid.Size / 2;
        for (var k = -10; k <= 10; k += 5) w.PlaceRoad(new(28, y + k), new(60, y + k), 2);
        w.PlaceRoad(new(28, y - 10), new(28, y + 10), 4);
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(28, y), 4);
        w.PlaceUtility(new(58, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(56, y + 1), BuildingKind.WaterPump);
        w.PlaceUtility(new(54, y + 1), BuildingKind.SewagePlant);
        w.PaintZone(new(29, y - 9), new(60, y - 1), ZoneType.Residential);
        for (var x = 32; x < 60; x += 6) w.PaintZone(new(x, y - 6), new(x, y - 6), ZoneType.Commercial, low: true);
        w.PaintZone(new(29, y + 6), new(60, y + 9), ZoneType.Commercial);
        return w;
    }

    /// <summary>Homes in the west, factories in the east, one street between them and no transit: quick enough to tune with.</summary>
    private static SimWorld Boom()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.Money = 50_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(102, y), 4);
        foreach (var x0 in new[] { 28, 70 })
        {
            for (var k = -10; k <= 10; k += 5) if (k != 0) w.PlaceRoad(new(x0, y + k), new(x0 + 20, y + k), 2);
            for (var k = 0; k <= 20; k += 5) w.PlaceRoad(new(x0 + k, y - 10), new(x0 + k, y + 10), 2);
            for (var k = 0; k < 20; k += 10)
            {
                // what the homes need stands out beyond the factories, where it spoils nobody's land
                var at = x0 == 70 ? x0 + k + 1 : 92 + k / 2;
                foreach (var (dx, dy, kind) in new[] { (0, 1, BuildingKind.PowerPlant), (2, 1, BuildingKind.WaterPump), (0, x0 == 70 ? 3 : -2, BuildingKind.SewagePlant), (2, x0 == 70 ? 3 : -2, BuildingKind.GarbageDump) })
                    if (!w.PlaceUtility(new(at + dx, y + dy), kind)) throw new InvalidOperationException($"no room for {kind}");
            }
            for (var by = -10; by < 10; by += 5)
            for (var bx = 0; bx < 20; bx += 5)
            {
                Int2 from = new(x0 + bx + 1, y + by + 1), to = new(x0 + bx + 4, y + by + 4);
                if (x0 == 70) w.PaintIndustry(from, to, IndustryKind.Manufacturing);
                else if (bx == 5 && by == -5) w.PaintZone(from, to, ZoneType.Commercial);
                else PaintHomes(w, from, to);
            }
        }
        w.Budget.Money = 150_000;
        return w;
    }

    /// <summary>The boom town with half its homes and half its factories left empty: about five thousand people on the one street.</summary>
    private static SimWorld BoomHalf()
    {
        var w = Boom();
        var y = Grid.Size / 2;
        w.Budget.Money = 50_000_000;
        foreach (var x0 in new[] { 28, 70 })
            for (var by = 0; by < 10; by += 5)
            for (var bx = 0; bx < 20; bx += 5)
                w.PaintZone(new(x0 + bx + 1, y + by + 1), new(x0 + bx + 4, y + by + 4), ZoneType.None);
        w.Budget.Money = 150_000;
        return w;
    }

    /// <summary>The demo town without any transit, next to two big new industrial districts: the speed check for a jammed city.</summary>
    private static SimWorld BoomLarge()
    {
        var w = DemoCity.Create(42, 40);
        w.Budget.Money = 50_000_000;
        foreach (var l in w.Metro.Lines.ToList()) w.DeleteMetroLine(l.Id);
        foreach (var l in w.Buses.Lines.ToList()) w.DeleteBusLine(l.Id);
        // districts north and south of town, on the same street grid
        foreach (var y0 in new[] { 36, 104 })
        {
            for (var k = 0; k <= 20; k += 5) w.PlaceRoad(new(28, y0 + k), new(68, y0 + k), 2);
            for (var k = 0; k <= 40; k += 10) w.PlaceRoad(new(28 + k, Math.Min(y0, 60)), new(28 + k, Math.Max(y0 + 20, 100)), 2);
            var kind = y0 == 36 ? IndustryKind.Manufacturing : IndustryKind.Electronics;
            for (var k = 0; k < 20; k += 5) w.PaintIndustry(new(29, y0 + k + 1), new(68, y0 + k + 4), kind);
            for (var x = 29; x < 60; x += 10)
            {
                w.PlaceUtility(new(x, y0 + 1), BuildingKind.PowerPlant);
                w.PlaceUtility(new(x + 2, y0 + 1), BuildingKind.WaterPump);
                w.PlaceUtility(new(x + 4, y0 + 1), BuildingKind.SewagePlant);
                w.PlaceUtility(new(x + 6, y0 + 1), BuildingKind.PowerPlant);
                w.PlaceUtility(new(x, y0 + 3), BuildingKind.WaterPump);
                w.PlaceUtility(new(x + 2, y0 + 3), BuildingKind.SewagePlant);
            }
        }
        w.PlaceUtility(new(57, 82), BuildingKind.ElementarySchool);
        w.PlaceUtility(new(57, 87), BuildingKind.ElementarySchool);
        w.PlaceUtility(new(47, 87), BuildingKind.HighSchool);
        w.Budget.Money = 150_000;
        return w;
    }
}
