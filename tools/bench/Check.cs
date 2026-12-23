using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenCity.Sim;

/// <summary>
/// Tells whether the simulation still does exactly what it did before a change that must not alter it: it drives a few cities and compares a digest of each game hour.
/// usage: check --make=DIR            grows the city the runs start from
///        check --write=DIR           records what the runs do now
///        check --against=DIR         compares with the record; exit code 1 and the first hour that differs if they part
///        [--seats=N] alters one figure, to see that the check notices; [--only=NAME,NAME]
/// </summary>
internal static class Check
{
    private const int Hour = 60 * SimClock.TicksPerGameMinute;

    private static readonly (string Name, Func<string, List<string>> Run)[] Runs =
    [
        ("night", d => Night(Aged(d))),
        ("signals", d => Drive(Aged(d, w => w.Traffic.FixedSignals = true), 6)),
        ("leap", d => Leap(Aged(d))),
        ("reload", d => Reload(Aged(d))),
        ("mayor", d => Mayor(Aged(d))),
        ("roads", d => RoadWorks(Aged(d))),
    ];

    /// <summary>Readings of a building that no save holds, besides those that are.</summary>
    private static readonly string[] BuildingReadings =
    [
        "Occupants", "LandValue", "OwnValue", "Powered", "Watered", "Sewered", "Garbage", "CollectedToday", "AccessCell", "Education", "VisitorsToday", "VisitorsYesterday",
        "BoardedToday", "BoardedYesterday", "Crime", "CrimeHeat", "FireRisk", "Health", "CustomersToday", "CustomersBound", "OnTheWay", "DeliveriesToday", "Packed", "LoadsWaiting",
    ];
    private static readonly Func<Building, object?>[] Readers = [.. BuildingReadings.Select(Reader)];

    private static int _seats;

    public static int Run(string[] args)
    {
        string? Option(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        if (Option("make") is { } make)
        {
            Make(make);
            return 0;
        }
        var dir = Option("write") ?? Option("against");
        if (dir is null)
        {
            Console.Error.WriteLine("give --make=DIR, --write=DIR or --against=DIR");
            return 2;
        }
        _seats = int.Parse(Option("seats") ?? "0");
        var only = Option("only")?.Split(',');
        var runs = Runs.Where(r => only is null || only.Contains(r.Name)).ToArray();
        var clock = Stopwatch.StartNew();
        var got = new List<string>[runs.Length];
        // each run spreads its own driving over the cores as well
        Parallel.For(0, runs.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
        {
            got[i] = runs[i].Run(dir);
            Console.Error.WriteLine($"  {runs[i].Name}: {clock.Elapsed.TotalSeconds:F0} s");
        });
        var differs = false;
        for (var i = 0; i < runs.Length; i++)
        {
            var file = Path.Combine(dir, runs[i].Name + ".txt");
            if (Option("write") is not null)
            {
                File.WriteAllLines(file, got[i]);
                continue;
            }
            var was = File.ReadAllLines(file);
            var at = Enumerable.Range(0, Math.Max(was.Length, got[i].Count)).FirstOrDefault(n => was.ElementAtOrDefault(n) != got[i].ElementAtOrDefault(n), -1);
            Console.WriteLine(at < 0 ? $"{runs[i].Name}: same" : $"{runs[i].Name}: DIFFERS\n  was {was.ElementAtOrDefault(at)}\n  now {got[i].ElementAtOrDefault(at)}");
            differs |= at >= 0;
        }
        Console.WriteLine($"{clock.Elapsed.TotalSeconds:F0} s");
        return differs ? 1 : 0;
    }

    /// <summary>The demo town a few days on, at six in the morning, with some buildings about to be given up and some about to be cleared away.</summary>
    private static void Make(string dir)
    {
        Directory.CreateDirectory(dir);
        var w = DemoCity.Create(42);
        w.Budget.Money = 5_000_000;
        w.BeginLeap();
        while (w.Clock.Day < 6 || w.Clock.MinuteOfDay < 360) w.Step();
        w.EndLeap();
        var n = 0;
        foreach (var b in w.Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned }) continue;
            if (++n % 9 == 0) b.BadDays = 4;
            else if (n % 40 == 1) (b.Abandoned, b.AbandonedDays) = (true, 2);
        }
        using var f = File.Create(Path.Combine(dir, "city.json"));
        SaveGame.Save(w, f);
        Console.WriteLine($"day {w.Clock.Day}: {w.Population} people, {n} zoned buildings");
    }

    private static SimWorld Aged(string dir, Action<SimWorld>? with = null)
    {
        using var f = File.OpenRead(Path.Combine(dir, "city.json"));
        var w = SaveGame.Load(f);
        if (_seats > 0) w.Tuning.CarSeats = _seats;
        with?.Invoke(w);
        return w;
    }

    private static List<string> Drive(SimWorld w, int hours, List<string>? log = null)
    {
        log ??= [];
        for (var h = 0; h < hours; h++)
        {
            try
            {
                for (var t = 0; t < Hour; t++) w.Step();
            }
            catch (Exception e)
            {
                // nothing moves any more after this: how far it got, and what stopped it, is all there is to compare
                log.Add($"{Digest(w)} stopped at tick {w.Clock.Tick}: {e.GetType().Name}");
                return log;
            }
            log.Add(Digest(w));
        }
        return log;
    }

    /// <summary>The evening rush, midnight with its accounts, and the first hours after; the mornings are left to the other runs.</summary>
    private static List<string> Night(SimWorld w)
    {
        w.BeginLeap();
        while (w.Clock.MinuteOfDay < 15 * 60) w.Step();
        w.EndLeap();
        return Drive(w, 11);
    }

    private static List<string> Leap(SimWorld w)
    {
        w.BeginLeap();
        var log = Drive(w, 50);
        w.EndLeap();
        return Drive(w, 1, log);
    }

    private static List<string> Reload(SimWorld w)
    {
        var log = Drive(w, 3);
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        s.Position = 0;
        return Drive(SaveGame.Load(s), 3, log);
    }

    /// <summary>What a player does to a running city short of changing its streets.</summary>
    private static List<string> Mayor(SimWorld w)
    {
        var log = Drive(w, 2);
        w.StartFire(w.Buildings.First(b => b is { Zone: ZoneType.Residential, Abandoned: false })!.Cell);
        log = Drive(w, 1, log);
        w.Bulldoze(w.Buildings.First(b => b is { IsMall: true, Abandoned: false })!.Cell, w.Buildings.First(b => b is { IsMall: true, Abandoned: false })!.Cell);
        w.Bulldoze(w.Buildings.First(b => b is { Kind: BuildingKind.PoliceStation })!.Cell, w.Buildings.First(b => b is { Kind: BuildingKind.PoliceStation })!.Cell);
        w.DeleteBusLine(w.Buses.Lines[0].Id);
        w.SetMetroTrains(w.Metro.Lines[0].Id, 5);
        w.Budget.SetTax(ZoneType.Residential, 13);
        w.TakeLoan();
        log = Drive(w, 2, log);
        w.DeleteMetroLine(w.Metro.Lines[0].Id);
        return Drive(w, 1, log);
    }

    /// <summary>Streets that go, turn one-way and lead out of the map while people drive on them.</summary>
    private static List<string> RoadWorks(SimWorld w)
    {
        var log = Drive(w, 2);
        int x0 = DemoCity.WestX, y0 = Grid.Size / 2 - 20;
        w.Bulldoze(new(x0 + 15, y0 + 6), new(x0 + 15, y0 + 9));
        w.ToggleOneWay(new(x0 + 25, y0 + 12));
        w.PlaceRoad(new(x0, y0 + 40), new(0, y0 + 40), 2);
        return Drive(w, 2, log);
    }

    /// <summary>One line for a moment of the city: the save it would make, the vehicles to the last bit, and readings that no save holds, each on its own so that a difference shows where to look.</summary>
    private static string Digest(SimWorld w)
    {
        using var save = new MemoryStream();
        SaveGame.Save(w, save);
        save.Position = 0;
        var parts = new List<string>();
        // the save's own order of fields may change, its contents may not
        foreach (var (key, value) in JsonNode.Parse(save)!.AsObject().OrderBy(p => p.Key, StringComparer.Ordinal))
            parts.Add($"{key}={value?.ToJsonString(new JsonSerializerOptions())}");
        var vehicles = new List<VehicleView>();
        w.SnapshotVehicles(vehicles);
        var trains = new List<MetroTrainView>();
        w.SnapshotTrains(trains);
        var cars = vehicles.Select(v => FormattableString.Invariant($"{v.X:R} {v.Z:R} {v.Heading:R} {v.Speed:R} {v.Kind} {v.Seed} {v.Tag}")).Concat(trains.Select(t => FormattableString.Invariant($"{t.X:R} {t.Z:R} {t.Heading:R} {t.Line} {t.Riders} {t.AtStation}")));
        var buildings = w.Buildings.Where(b => b is not null).Select(b => FormattableString.Invariant($"{b!.Id}:") + string.Join(',', Readers.Select(r => FormattableString.Invariant($"{r(b)}"))));
        var figures = FormattableString.Invariant($"""
            {w.DemandR:R} {w.DemandC:R} {w.DemandI:R} {w.Jobs} {w.Employed} {w.Unemployed} {w.OutsideJobs} {w.PowerSpare} {w.WaterSpare} {w.SewerSpare}
            {w.BusesOut} {w.BusTripsInProgress} {w.BusRidersGaveUp} {w.MetroTripsInProgress} {w.MetroRidersGaveUp} {w.TransfersToday} {w.WaitingForCompany} {w.PeopleInCars}
            {w.CrimeRate:R} {w.CaughtToday} {w.PatrolCarsOut} {w.HealthRate:R} {w.FiresOutToday} {w.BurnedToday} {w.TreatedToday} {w.MissedToday} {w.Education:R} {w.ThroughToday} {w.QueuedOutside}
            """);
        var seen = FormattableString.Invariant($"day {w.Clock.Day} {w.Clock.MinuteOfDay / 60:00}h people={w.Population} cars={w.Traffic.Count} derelict={w.Buildings.Count(b => b is { Abandoned: true })} lots={w.Buildings.Count(b => b is not null)} ")
            + $"bus={w.BusRidersWaiting} metro={w.Metro.RidersToday} trucks={w.GarbageTrucksOut} deliveries={w.DeliveriesOut} visitors={w.VisitorCarsOut} crimes={w.CrimesToday} fires={w.FiresToday} calls={w.CallsToday}";
        return $"{seen} | save {Hash(parts)} vehicles {Hash(cars)} buildings {Hash(buildings)} figures {Hash([figures])}";
    }

    private static string Hash(IEnumerable<string> lines)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var l in lines) h.AppendData(System.Text.Encoding.UTF8.GetBytes(l + "\n"));
        return Convert.ToHexString(h.GetHashAndReset())[..12];
    }

    /// <summary>By name, as a reading may turn from a field into a property.</summary>
    private static Func<Building, object?> Reader(string name)
    {
        if (typeof(Building).GetField(name) is { } f) return f.GetValue;
        var p = typeof(Building).GetProperty(name, BindingFlags.Public | BindingFlags.Instance) ?? throw new MissingMemberException(nameof(Building), name);
        return p.GetValue;
    }
}
