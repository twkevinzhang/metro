using OpenCity.Sim;

/// <summary>The large city on roads: an elevated ring from the highway through the middle and back, longer green on the main street, car parks that charge, and coaches from outside with buses to meet them. No metro.</summary>
internal sealed partial class LargeCity
{
    private const int Main = 80, West = SimWorld.HighwayX;
    /// <summary>Where the elevated roads run through town. They do not lead to the highway: next to nobody came that way.</summary>
    private const int North = 70, South = 90, WestEnd = 33, East = 68;

    /// <summary>An old town in the west, where people live next to the plants, and the large employers of later on in the east: the elevated roads are what people go to those by. Logistics has to be near the highway.</summary>
    private static readonly string[] RoadMap =
    [
        "RRSRRRRRR",
        "RCRRPRRCR",
        "RRRRRRSRR",
        "SRPRRRPEP",
        "RRMPRRSEH",
        "LMCRSRRMH",
        "LMCRURRMR",
        "RRMPRRPEE",
        "SRPRRRSMR",
        "RRMRRRRRR",
        "RCRRARRCR",
        "RRSRRRSRR",
    ];
    private const int PeopleAtHandOver = 38_000;
    private int _terminal = -1;
    /// <summary>The day the ring was closed; 0 before that.</summary>
    private int _ringDay;

    /// <summary>Played for so many days at least, and then until the ring is open, all else is built and the city is large.</summary>
    public static SimWorld PlayOnRoads(int seed, int days)
    {
        var city = new LargeCity(seed, 48_000, ring: true);
        Must(city.Build('R'));
        var p = city.p;
        Extras.For(p)
            .Landmark(0, BuildingKind.NightMarket, Middle, Planned)
            .Landmark(1, BuildingKind.ConventionCenter, Middle, Planned)
            .RushBuses(20_000, 2)
            .Freight(new(Main - 32, Y0))
            .Highway(new(Grid.Size - 1, Main), new(X0 + 46, Main));
        p.RunTo(days + 1, city.Look);
        while ((city._ringDay == 0 || p.Left > 0 || city.W.Population < PeopleAtHandOver || !city.W.Buildings.Any(b => b is { Industry: IndustryKind.Headquarters, Abandoned: false }) || city.W.Signature is null) && p.Day < 100)
        {
            p.RunTo(p.Day + 1, city.Look);
            global::Play.Keep(p);
        }
        city.HandOver();
        // the busiest junction that gains most from going round
        Must(city.W.PlaceRoundabout(new(43, 65), RoundaboutSize.Small));
        return city.W;
    }

    /// <summary>A few days in which nothing more is built, for people to find their ways and for some money to come in.</summary>
    private void HandOver()
    {
        p.Reserve = 60_000;
        p.RunTo(p.Day + 3, Look);
        Tell();
    }

    /// <summary>Coaches that stop next to the metro, so that whoever comes in from outside can go on by train, on the lot that costs the fewest people their place.</summary>
    private bool CoachesAtStation()
    {
        if (W.Budget.Money < Specs.CoachTerminalCost + 2_000 + p.Reserve) return false;
        var stations = W.Buildings.Where(b => b is { Kind: BuildingKind.MetroStation }).Select(b => b!.Cell).OrderBy(c => c.X).ToList();
        var lots = from s in stations
                   from x in Enumerable.Range(s.X - 4, 9)
                   from y in Enumerable.Range(s.Y - 4, 9)
                   let c = new Int2(x, y)
                   where W.CanPlace(c, BuildingKind.CoachTerminal) && W.AccessFor(c, BuildingKind.CoachTerminal) is >= 0 and var road && Grid.FromIndex(road).ManhattanTo(s) <= 2
                   select (At: c, Gone: Gone(c));
        var found = lots.OrderBy(l => l.Gone).ToList();
        if (found.Count == 0) throw new InvalidOperationException("no lot for coaches at a station");
        Must(W.PlaceUtility(found[0].At, BuildingKind.CoachTerminal));
        _terminal = W.BuildingAt[Grid.Index(found[0].At)];
        p.Say($"coach terminal at {found[0].At}, {found[0].Gone} people had to go");
        return true;
    }

    private void PlanRing()
    {
        // the highway brings workers in
        _jobsAhead = 1.4;
        var parks = new CarParks(p, Lots);
        p.First = () =>
        {
            if (W.Population > 8_000) Lights();
            // the days until enough people have learnt what the new firms ask for are lean ones
            if (W.Population > 30_000 && _ringDay > 0) p.Reserve = 50_000;
            return parks.Park();
        };
        p.Plan("coaches and the buses that meet them", Coaches, () => W.ExternalWorkers >= 500 && W.Population > 6_000);
        p.Plan("elevated road north", () => Deck(new(WestEnd, North), new(East, North), AlongTown(North)), () => W.Population > 12_000);
        p.Plan("buses to the works", () => Shuttle("works", (63, 77), (63, 72), (63, 67), (63, 87), (63, 92)), () => W.Population > 18_000 && _terminal >= 0);
        p.Plan("elevated road south", () => Deck(new(WestEnd, South), new(East, South), AlongTown(South)), () => W.Population > 22_000);
        p.Plan("elevated road in the east", () =>
        {
            // down a street short of the main one from either side, so as not to end at its lights
            if (!Deck(new(East, North), new(East, South), [.. Pair(new(East, Main - 6), Dir4.S), .. Pair(new(East, Main + 6), Dir4.N)])) return false;
            _ringDay = p.Day;
            return true;
        }, () => W.Population > 30_000 && Raised(East, North) && Raised(East, South));
    }

    private bool Raised(int x, int y) => W.Roads.IsCovered(Grid.Index(x, y));

    /// <summary>Up in the morning where people live, and down where they work; the same the other way in the evening.</summary>
    private static Ramp[] AlongTown(int y) => [.. Pair(new(34, y), Dir4.W), .. Pair(new(44, y), Dir4.W), .. Pair(new(57, y), Dir4.E), .. Pair(new(62, y), Dir4.E), .. Pair(new(67, y), Dir4.E)];

    /// <summary>A ramp down as far as a cell of the street, the last before a junction, and one up from there the other way.</summary>
    private static Ramp[] Pair(Int2 last, Dir4 down)
    {
        var up = (Dir4)(((int)down + 2) & 3);
        var step = Dirs.Offsets[(int)up];
        return [new Ramp(new(last.X + step.X * (Ramp.Length - 1), last.Y + step.Y * (Ramp.Length - 1)), down, true, true), new Ramp(last, up, false, true)];
    }

    /// <summary>An elevated road with its ramps, all of it at once: half of one is of no use. The street under it in town is laid if it is not there yet.</summary>
    private bool Deck(Int2 a, Int2 b, Ramp[] ramps)
    {
        var cost = W.QuoteDeck(a, b, 4) + W.QuoteRoad(a, b, 4) + ramps.Length * Ramp.Length * SimWorld.RoadCost(2) * SimWorld.DeckCostFactor;
        if (W.Budget.Money < cost + p.Reserve) return false;
        var had = W.Budget.Money;
        Do(p.Lay(a.X, a.Y, b.X, b.Y, 4), "street");
        Do(W.PlaceDeck(a, b, 4), $"deck {a} {b} {W.WhyNoDeck(a, b, 4)}");
        foreach (var r in ramps) Do(W.PlaceRamp(r), $"ramp {r} {W.WhyNoRamp(r)}");
        p.Say($"elevated road to {b} for {had - W.Budget.Money}");
        return true;

        void Do(bool ok, string what) { if (!ok) throw new InvalidOperationException($"day {p.Day}: {what}"); }
    }

    // ---- coaches and buses

    /// <summary>The terminal on the main street among the works, the depot, and the first line from its door, all on one day.</summary>
    private bool Coaches()
    {
        if (W.Budget.Money < Specs.CoachTerminalCost + Specs.BusDepotCost + 2_000 + p.Reserve) return false;
        var lots = from x in Enumerable.Range(64, 8)
                   from y in new[] { Main - 2, Main + 1 }
                   let c = new Int2(x, y)
                   where W.CanPlace(c, BuildingKind.CoachTerminal) && W.AccessFor(c, BuildingKind.CoachTerminal) is >= 0 and var road && Grid.FromIndex(road).Y == Main
                   select (At: c, Gone: Gone(c));
        var found = lots.OrderBy(l => l.Gone).ToList();
        if (found.Count == 0) throw new InvalidOperationException("no lot for coaches among the works");
        Must(W.PlaceUtility(found[0].At, BuildingKind.CoachTerminal));
        _terminal = W.BuildingAt[Grid.Index(found[0].At)];
        Must(Depot());
        return Shuttle("main street", (51, Main), (46, Main), (41, Main), (36, Main), (30, Main));
    }

    /// <summary>Between the plants, along the main street next to the highway.</summary>
    private static readonly Int2[] EntryLots = [new(22, 78), new(23, 78), new(22, 81), new(23, 81), new(26, 78), new(26, 81), new(21, 78), new(21, 81)];

    /// <summary>People who lose their place to a lot of two by two.</summary>
    private int Gone(Int2 c) => new[] { c, new(c.X + 1, c.Y), new(c.X, c.Y + 1), new(c.X + 1, c.Y + 1) }.Select(k => W.BuildingAt[Grid.Index(k)]).Where(id => id >= 0).Distinct().Sum(id => W.Buildings[id]!.Occupants);

    /// <summary>No bus leaves without one.</summary>
    private bool Depot()
    {
        if (EntryLots.Where(c => W.CanPlace(c, BuildingKind.BusDepot)).Cast<Int2?>().FirstOrDefault() is not { } at) throw new InvalidOperationException("depot");
        return p.Put(at.X, at.Y, BuildingKind.BusDepot);
    }

    /// <summary>A bus line from the door of the terminal.</summary>
    private bool Shuttle(string name, params (int X, int Y)[] stops)
    {
        // no farther than the street goes by now
        var cells = stops.Select(s => new Int2(s.X, s.Y)).Where(c => W.Roads.IsRoad(c)).Prepend(Grid.FromIndex(W.Buildings[_terminal]!.AccessCell)).ToArray();
        foreach (var c in cells)
            if (!W.Buses.Stops.ContainsKey(Grid.Index(c)) && !W.ToggleBusStop(c)) throw new InvalidOperationException($"no stop at {c}: {W.WhyNoBusStop(c)}");
        Must(W.CreateBusLine(cells, false));
        W.SetLineBuses(W.Buses.Lines[^1].Id, 6);
        p.Say($"buses {name}: {cells.Length} stops");
        return true;
    }

    // ---- the main street

    /// <summary>Longer green on the main street, wherever it has lights by now that do not favour it yet.</summary>
    private void Lights()
    {
        int first = West + 1, end = first;
        while (W.Roads.IsRoad(Grid.Index(end + 1, Main))) end++;
        // from one that has it already it would be taken away
        while (first < end && !(W.Roads.HasLights(Grid.Index(first, Main)) && (W.Roads.Arterial[Grid.Index(first, Main)] & 1) == 0)) first++;
        if (first == end) return;
        Int2 a = new(first, Main), b = new(end, Main);
        if (W.PlanArterial(a, b) is { Why: Obstacle.None, On: true } plan && W.Budget.Money > plan.Cost + p.Reserve && W.SetArterial(a, b)) p.Say($"longer green at {plan.Junctions.Count} junctions");
    }

    // ---- lots

    /// <summary>Lots for a car park in the blocks of the plan, but for those kept for schools, parks and firms to come.</summary>
    private IEnumerable<Int2> Lots()
    {
        for (var j = 0; j < _map.Length; j++)
            for (var i = 0; i < _map[j].Length; i++)
            {
                if ("SPUA".Contains(_map[j][i]) || _map[j][i] != 'R' && _todo[_map[j][i]].Contains((i, j))) continue;
                for (var y = 1; y <= 3; y++)
                    for (var x = 1; x <= 3; x++) yield return new(X0 + i * 5 + x, Y0 + j * 5 + y);
            }
    }

    // ---- what came of it

    private void Tell() => Tell(p, _terminal, _ringDay);

    public static void Tell(Player p, int terminal = -1, int ringDay = 0)
    {
        var W = p.W;
        var lots = W.Buildings.Where(b => b is { Kind: BuildingKind.CarPark or BuildingKind.ParkingGarage }).Select(b => b!).ToList();
        var firms = W.Buildings.Where(b => b is { Zone: ZoneType.Industrial, Abandoned: false }).Select(b => b!).ToList();
        Console.WriteLine($"ring open since day {ringDay}; decks {Enumerable.Range(0, Grid.CellCount).Count(W.Roads.IsCovered)} cells, ramps {W.Roads.Ramps.Count}, interchanges {string.Join(' ', W.Roads.Interchanges.Select(i => $"{i.Centre} {i.Aloft}"))}, longer green at {W.Roads.Arterial.Count(a => a != 0)}");
        Console.WriteLine($"car parks {lots.Count(l => l.Kind == BuildingKind.CarPark)} flat {lots.Count(l => l.Kind == BuildingKind.ParkingGarage)} garages, {lots.Sum(l => W.ParkingOf(l.Id).Spaces)} spaces, {lots.Sum(l => W.ParkingOf(l.Id).StoppedYesterday)} cars yesterday; without a space {firms.Sum(b => W.ParkingOf(b.Id).MissedYesterday)} of {firms.Sum(b => b.Occupants)} staff");
        Console.WriteLine($"coaches {(terminal >= 0 ? W.CoachesOf(terminal) : null)}; buses {string.Join("; ", W.Buses.Lines.Select(l => $"{l.Buses} buses {l.RidersYesterday} riders {l.BalanceYesterday}"))}");
        Console.WriteLine($"metro {string.Join("; ", W.Metro.Lines.Select(l => $"{l.RidersYesterday} riders"))}");
        Console.WriteLine($"red dots: police {W.LeftOut(BuildingKind.PoliceStation):P0} fire {W.LeftOut(BuildingKind.FireStation):P0} doctor {W.LeftOut(BuildingKind.Clinic):P0} school {W.LeftOut(BuildingKind.ElementarySchool):P0}");
        Console.WriteLine(p.Report());
    }
}
