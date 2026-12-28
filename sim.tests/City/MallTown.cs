namespace OpenCity.Sim.Tests.City;

/// <summary>
/// A town on one long street: homes in the west, factories in the middle and shops wherever a test wants them.
/// Every building has the size the test gives it and keeps it.
/// </summary>
internal static class MallTown
{
    public const int Day = SimClock.TicksPerDay;
    public static readonly int Y = Grid.Size / 2;

    public static SimWorld Create(int homes = 32, int factories = 28, bool metro = false, params (int x, int level)[] malls)
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(120, Y), 4);
        foreach (var (x, kind) in new[] { (90, BuildingKind.PowerPlant), (92, BuildingKind.WaterPump), (94, BuildingKind.SewagePlant), (96, BuildingKind.GarbageDump), (98, BuildingKind.PowerPlant), (100, BuildingKind.WaterPump) })
            Assert.True(w.PlaceUtility(new(x, Y + 1), kind));
        // with a metro, a way through to the street of the stations keeps one lot free beside each
        int Lot(int x, int gap) => metro && x >= gap ? x + 1 : x;
        for (var i = 0; i < homes; i++) Grow(w, new(Lot(28 + i / 2, 37), i % 2 == 0 ? Y - 1 : Y + 1), ZoneType.Residential, 2);
        for (var i = 0; i < factories; i++) Grow(w, new(Lot(62 + i / 2, 69), i % 2 == 0 ? Y - 1 : Y + 1), ZoneType.Industrial, 2);
        foreach (var (x, level) in malls) Grow(w, new(x, Y - 1), ZoneType.Commercial, level);
        if (metro)
        {
            Int2 a = new(36, Y - 2), b = new(86, Y - 2);
            w.PlaceRoad(new(a.X, Y - 3), new(b.X, Y - 3), 2);
            foreach (var x in new[] { 37, 69, 87 }) w.PlaceRoad(new(x, Y - 3), new(x, Y), 2);
            Assert.True(w.PlaceStation(a));
            Assert.True(w.PlaceStation(b));
            Assert.True(w.CreateMetroLine([a, b], false));
        }
        w.Prebuild(40); // people move in, jobs are taken
        Assert.True(w.Population >= homes * 30, $"population {w.Population}");
        return w;
    }

    /// <summary>Power and water for whatever stands, where a test has no use for plants. Until the city next looks at its supplies.</summary>
    public static void LightUp(this SimWorld w)
    {
        foreach (var b in w.Buildings)
            if (b is not null) (b.Powered, b.Watered) = (true, true);
        w.RecomputeCivic();
    }

    /// <summary>Puts up one building, whatever the demand, and fixes its size.</summary>
    public static Building Grow(SimWorld w, Int2 cell, ZoneType zone, int level, bool low = false)
    {
        w.PaintZone(cell, cell, zone, low);
        var b = w.Build(cell);
        b.Level = (byte)level;
        b.Stock = 1_000_000;
        Fix(w, b);
        return b;
    }

    /// <summary>Puts up one building of a kind of industry, whatever the demand, and fixes its size.</summary>
    public static Building GrowIndustry(SimWorld w, Int2 cell, IndustryKind kind, int level)
    {
        Assert.True(w.PaintIndustry(cell, cell, kind));
        var b = w.Build(cell);
        b.Level = (byte)level;
        Fix(w, b);
        return b;
    }

    /// <summary><see cref="RunTo"/> in a town whose factories never get a load ready: they would bring it to a mall short of goods themselves.</summary>
    public static void RunToWithIdleFactories(this SimWorld w, int day, int hour)
    {
        while (w.Clock.Day < day || w.Clock.HourOfDay < hour)
        {
            foreach (var b in w.Buildings)
                if (b is { Zone: ZoneType.Industrial }) b.Packed = 0;
            w.Step();
        }
    }

    public static int ParkLoadsYesterday(this Building m) => m.RecentParkLoads.FirstOrDefault();
    public static int OutsideLoadsYesterday(this Building m) => m.RecentOutsideLoads.FirstOrDefault();

    /// <summary>Land of the other density: what stands on it neither grows nor changes by itself.</summary>
    public static void Fix(SimWorld w, Building b) => w.LowDensity[Grid.Index(b.Cell)] = !b.Low;

    /// <summary>Has cars of nobody's stand on the spaces a building has left, all but so many: whoever finds none has to walk or ride.</summary>
    public static void FillSpaces(this SimWorld w, Building b, int but = 0)
    {
        while (w.Parks.Report(b.Id) is var now && now.Taken < now.Spaces - but) Assert.True(w.Parks.Take(b.Id, staff: false) >= 0);
    }

    public static Building At(this SimWorld w, int x) => w.BuildingOn(new(x, Y - 1))!;

    public static void Run(this SimWorld w, int ticks)
    {
        for (var i = 0; i < ticks; i++) w.Step();
    }

    public static void RunTo(this SimWorld w, int day, int hour)
    {
        while (w.Clock.Day < day || w.Clock.HourOfDay < hour) w.Step();
    }

    /// <summary>Steps until the condition holds; false when it never does within the ticks.</summary>
    public static bool RunUntil(this SimWorld w, Func<bool> done, int maxTicks)
    {
        for (var i = 0; i < maxTicks; i++)
        {
            if (done()) return true;
            w.Step();
        }
        return done();
    }

    public static IEnumerable<Building> Malls(this SimWorld w) => w.Buildings.Where(b => b is { IsMall: true, Abandoned: false })!;
}
