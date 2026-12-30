using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>A bar of shares. <paramref name="Unit"/> is the text key of what is counted.</summary>
public readonly record struct ViewBar(List<Slice> Slices, string Unit);

/// <summary>One column out of many, such as a station with its queue.</summary>
/// <param name="High">Of the height there is, 0..1.</param>
public readonly record struct Pillar(string Text, float High, Color Color);

/// <summary>What the chart of one map shows, read under the sim lock: any of these may be missing.</summary>
/// <param name="Value">The one figure at the right of its name; <paramref name="ValueKey"/> says what it is.</param>
public sealed record ViewFigures(string View, string Icon, string Value = "", string? ValueKey = null)
{
    public Pressure? Load;
    public ViewBar[] Bars = [];
    /// <summary>People by the minutes to work, <see cref="CityFolk.Step"/> to a place.</summary>
    public int[]? Minutes;
    public float Average;
    public List<Pillar>? Pillars;
    /// <summary>How high more than fits would begin, 0..1.</summary>
    public float? Limit;
    public IndustryFigures[]? Firms;
    public (string Icon, string Key, string Text)[] Chips = [];
}

/// <summary>What the panel of a field of city life shows, a chart for each of its maps.</summary>
public sealed record FieldFigures(Domain Field, ViewFigures[] Views)
{
    /// <summary>What is neither good nor bad.</summary>
    private static readonly Color Neutral = new(0.62f, 0.66f, 0.72f);
    private const string People = "unit.people", Cells = "unit.cells", Buildings = "unit.buildings";
    /// <summary>More would be too thin to tell apart.</summary>
    private const int MostPillars = 40;

    public static FieldFigures? Read(SimWorld w, Domain field)
    {
        ViewFigures[]? views = field switch
        {
            Domain.Roads => Roads(w),
            Domain.Homes => Homes(w),
            Domain.Shops => Shops(w),
            Domain.Industry => Industry(w),
            Domain.Power => [Supply(w, field, "power", BuildingKind.PowerPlant, w.PowerSpare, b => b.Powered, w.PowerReaches)],
            Domain.Water => [Supply(w, field, "water", BuildingKind.WaterPump, w.WaterSpare, b => b.Watered, w.WaterReaches)],
            Domain.Sewage => [Supply(w, field, "sewage", BuildingKind.SewagePlant, w.SewerSpare, b => b.Sewered, w.SewerReaches)],
            Domain.Garbage => [Garbage(w)],
            Domain.Education => Education(w),
            Domain.Parks => Parks(w),
            Domain.Metro => Metro(w),
            Domain.Bus => Bus(w),
            Domain.Parking => [Parking(w)],
            Domain.Events => [Events(w)],
            _ => null,
        };
        return views is null ? null : new(field, views);
    }

    private static string Pct(double v) => $"{v * 100:0}%";
    private static string Share(double part, double all) => all > 0 ? Pct(part / all) : "–";
    private static string Signed(double v) => $"{v * 100:+0;-0;0}%";
    private static string Demand(double v) => string.Format(L10n.T("demand.now"), Signed(v));
    private static string Count(long n) => n.ToString("#,0");

    private static ViewBar Bar(string unit, params Slice[] slices) => new([.. slices.Where(s => s.Amount > 0)], unit);

    private static IEnumerable<Building> Standing(SimWorld w) => w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false })!;
    private static IEnumerable<Building> Dwellings(SimWorld w) => Standing(w).Where(b => b.Zone == ZoneType.Residential);

    /// <summary>Counts by what the map paints green, yellow and red.</summary>
    /// <param name="mark">0..1 as the map grades it.</param>
    private static ViewBar Graded(string words, string unit, IEnumerable<(float Mark, int Count)> all)
    {
        var count = new long[3];
        foreach (var (mark, n) in all) count[mark >= CityMood.Content ? 0 : mark >= CityMood.Sour ? 1 : 2] += n;
        return Bar(unit,
            new(words + ".good", "smile", Domains.Good, count[0]), new(words + ".soso", "meh", Domains.Mid, count[1]), new(words + ".bad", "frown", Domains.Bad, count[2]));
    }

    /// <summary>The people of these buildings by how long theirs take to work.</summary>
    private static ViewFigures Commute(string view, IEnumerable<Building> of)
    {
        var minutes = new int[CityFolk.Places];
        double sum = 0;
        var people = 0;
        foreach (var b in of)
        {
            var takes = b.LastDay.Commute;
            if (takes <= 0) continue;
            minutes[Math.Min(CityFolk.Places - 1, (int)(takes / CityFolk.Step))] += b.Occupants;
            sum += takes * (double)b.Occupants;
            people += b.Occupants;
        }
        var average = people > 0 ? (float)(sum / people) : 0;
        return new(view, "clock", average > 0 ? string.Format(L10n.T("folk.average"), average.ToString("0")) : "–") { Minutes = minutes, Average = average };
    }

    private static ViewFigures[] Roads(SimWorld w)
    {
        // a stretch is as bad as its worst way out, as it is painted
        var count = new long[3];
        for (var i = 0; i < RoadNetwork.NodeCount; i++)
        {
            if (w.Roads.Lanes[i] == 0) continue;
            var worst = 0f;
            for (var d = 0; d < 4; d++) worst = Math.Max(worst, w.Traffic.Congestion(RoadNetwork.LinkId(i, d)));
            count[worst < CommuteRenderer.ShownJam ? 0 : worst < 0.7f ? 1 : 2]++;
        }
        return
        [
            new("roads.traffic", "traffic", Share(count[0], count.Sum()), "road.clear")
            {
                Bars = [Bar(Cells, new("road.clear", "tickOn", RoadRenderer.Heat(0), count[0]), new("road.slow", "clock", RoadRenderer.Heat(0.5f), count[1]), new("road.jam", "jam", RoadRenderer.Heat(1), count[2]))],
                Chips = [("car", "stat.cars", Count(w.Traffic.UnderWay)), ("oneway", "stat.through", Count(w.ThroughToday))],
            },
            Commute("roads.commute", Dwellings(w)),
        ];
    }

    /// <summary>The land set aside for some uses, by kind, or what is built and what is not where there is but one.</summary>
    private static int[] Land(SimWorld w)
    {
        var cells = new int[7];
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (w.Zones[i] == ZoneType.None) continue;
            // a shop goes by what it is, as on the map
            var low = w.Zones[i] != ZoneType.Industrial && w.BuildingAt[i] is >= 0 and var id && w.Buildings[id] is { Kind: BuildingKind.Zoned, Abandoned: false } b ? b.Low : w.LowDensity[i];
            cells[Palette.UseRow(w.Zones[i], low, w.Industry[i])]++;
        }
        return cells;
    }

    private static ViewBar Levels(IEnumerable<Building> of)
    {
        var count = new int[3];
        foreach (var b in of) count[b.Level - 1]++;
        return Bar(Buildings, [.. count.Select((n, i) => new Slice("level." + (i + 1), "#" + (i + 1), Palette.Level(i + 1), n, Row: i))]);
    }

    private static ViewFigures[] Homes(SimWorld w)
    {
        var homes = Dwellings(w).ToList();
        var (land, built, rooms, people) = (0, 0, 0L, 0L);
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (w.Zones[i] != ZoneType.Residential) continue;
            land++;
            if (w.BuildingAt[i] >= 0) built++;
        }
        var busy = homes.Count(b => w.BustleAt(b.Cell) >= w.Tuning.BustleNeeded);
        foreach (var b in homes) (rooms, people) = (rooms + b.Capacity, people + b.Occupants);
        return
        [
            new("homes.use", "zoneR", Demand(w.DemandR), "stat.demandR")
            {
                Bars = [Bar(Cells, new("land.built", "zoneR", Palette.Use(0).Lightened(0.2f), built), new("land.empty", "idleLand", Palette.Use(0).Lerp(Colors.White, 0.6f), land - built))],
            },
            new("homes.level", "levelUp") { Bars = [Levels(homes)] },
            new("homes.bustle", "walk", Share(busy, homes.Count), "bustle.share")
            {
                Bars = [Bar(Buildings, new("bustle.enough", "levelUp", Domains.Good, busy), new("bustle.few", "walk", Domains.Mid, homes.Count - busy))],
            },
            LandValue("homes.value", homes),
            new("homes.fill", "people", Share(people, rooms), "fill.share")
            {
                Bars = [Graded("fill", Buildings, homes.Select(b => (b.Capacity > 0 ? b.Occupants / (float)b.Capacity : 0, 1)))],
            },
            Commute("homes.commute", homes),
        ];
    }

    private static ViewFigures LandValue(string view, List<Building> of) => new(view, "coin", of.Count > 0 ? Pct(of.Average(b => b.LandValue)) : "–", "land.average")
    {
        Bars = [Graded("value", Buildings, of.Select(b => ((b.LandValue - 0.2f) / 0.7f, 1)))],
    };

    private static ViewFigures[] Shops(SimWorld w)
    {
        var shops = Standing(w).Where(b => b.Zone == ZoneType.Commercial).ToList();
        var malls = shops.Where(b => b.IsMall).ToList();
        var land = Land(w);
        var footfall = new int[4];
        for (var i = 0; i < Grid.CellCount; i++)
            if (w.MallLevelAt(i) is >= 0 and var level) footfall[level == 0 ? 3 : level - 1]++;
        return
        [
            new("shops.use", "zoneC")
            {
                Bars = [Bar(Cells, new("ZoneC.high", "zoneC", Palette.Use(1).Lightened(0.15f), land[1], Row: 1), new("ZoneC.low", "bag", Palette.Use(2), land[2], Row: 2))],
                Chips = [("zoneC", "stat.demandC", Signed(w.DemandC)), ("bag", "stat.demandCorner", Signed(w.DemandCorner))],
            },
            new("shops.level", "levelUp") { Bars = [Levels(shops)] },
            new("shops.footfall", "people")
            {
                Bars = [Bar(Cells, [.. footfall.Take(3).Select((n, i) => new Slice("crowd." + (i + 1), "#" + (i + 1), Palette.Level(i + 1), n, Row: i)).Reverse(), new("crowd.none", "cross", Domains.Bad, footfall[3], Row: 3)])],
            },
            Commute("shops.commute", shops),
            new("shops.freight", "truck", malls.Count > 0 ? Pct(malls.Average(b => b.Stock / (double)CommerceSpecs.StockCap(b.Level))) : "–", "stock.share")
            {
                Bars = [Graded("stock", Buildings, malls.Select(b => (b.Stock / (float)CommerceSpecs.StockCap(b.Level), 1)))],
            },
        ];
    }

    private static ViewFigures[] Industry(SimWorld w)
    {
        var kinds = new IndustryFigures[IndustrySpecs.Kinds];
        IndustryFigures.Read(w, kinds);
        var land = Land(w);
        var firms = Standing(w).Where(b => b.Industry != IndustryKind.None).ToList();
        var (taken, waiting, closed) = (0, 0, 0);
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (w.Industry[i] == IndustryKind.None) continue;
            if (w.BuildingAt[i] is >= 0 and var id && w.Buildings[id] is { Abandoned: false }) taken++;
            else if (w.IndustryBlockAt(i) != IndustryBlock.None) closed++;
            else waiting++;
        }
        var lorries = firms.Where(b => IndustrySpecs.RunsLorries(b.Industry) && b.LastDay.FreightRatio is not null).Select(b => b.LastDay.FreightRatio!.Value).ToList();
        var commute = Commute("industry.commute", firms);
        commute.Chips = [("globe", "stat.outsiders", $"{Count(w.ExternalWorkers)} / {Count(w.OutsiderLimit)}")];
        return
        [
            new("industry.kind", "zoneI")
            {
                Bars = [Bar(Cells, [.. IndustrySpecs.All.Select(k => new Slice(IndustryPanel.KeyOf(k), "zoneI", Palette.Industry(k), land[2 + (int)k], Row: 2 + (int)k))])],
                Firms = kinds,
            },
            new("industry.level", "levelUp") { Bars = [Levels(firms)] },
            new("industry.open", "job", Demand(w.DemandI), "stat.demandI")
            {
                Bars = [Bar(Cells, new("firm.taken", "tickOn", Domains.Good, taken), new("firm.waiting", "clock", Neutral, waiting), new("firm.closed", "cross", Domains.Bad, closed))],
            },
            commute,
            new("industry.freight", "truck", lorries.Count > 0 ? $"×{lorries.Average():0.0}" : "–", "freight.average")
            {
                Bars = [Graded("freight", Buildings, lorries.Select(r => (SimWorld.FreightScoreOf(r), 1)))],
            },
        ];
    }

    private static ViewFigures Supply(SimWorld w, Domain field, string name, BuildingKind plant, int spare, Func<Building, bool> served, Func<int, bool> reaches)
    {
        // the plants leave out whoever they cannot supply any more, but it is asked of them all the same
        var (capacity, unmet, on, off) = (0, 0, 0, 0);
        foreach (var b in w.Buildings)
        {
            if (b is null) continue;
            if (b is { Kind: BuildingKind.Zoned, Abandoned: false }) _ = served(b) ? on++ : off++;
            if (b.Kind == plant) capacity += Specs.UtilityCapacity;
            else if (!served(b) && b.AccessCell >= 0 && reaches(b.AccessCell)) unmet += UtilitySpecs.Load(b.Kind, b.Zone, b.Industry, b.Level, b.Abandoned);
        }
        var load = new Pressure(capacity - spare + unmet, capacity);
        return new(name + ".reach", name, $"{Count(load.Used)} / {Count(capacity)}", "stat.usage")
        {
            Load = load,
            Bars = [Bar(Buildings, new("supply.on." + field, name, Domains.Good, on), new("supply.off." + field, "cross", Domains.Bad, off))],
        };
    }

    private static ViewFigures Garbage(SimWorld w)
    {
        var (clean, some, piles) = (0, 0, 0);
        foreach (var b in Standing(w)) _ = b.TrashPile ? piles++ : b.Garbage > 0 ? some++ : clean++;
        return new("garbage.piles", "garbage", Count(piles), "stat.piles")
        {
            Bars = [Bar(Buildings, new("rubbish.none", "tickOn", Domains.Good, clean), new("rubbish.some", "garbage", Domains.Mid.Lerp(Domains.Good, 0.5f), some), new("rubbish.pile", "cross", Domains.Bad, piles))],
            Chips = [("truck", "stat.trucks", w.GarbageTrucksOut.ToString())],
        };
    }

    private static ViewFigures[] Education(SimWorld w)
    {
        ViewFigures School(string view, string icon, Schooling stage, string seats, params ViewBar[] first)
        {
            var s = w.SchoolCount(stage);
            return new(view, icon, $"{Count(s.Studying)} / {Count(s.Seats)}", seats)
            {
                Bars = [.. first, Bar(People, new("school.in", icon, Domains.Boon.Lightened(0.15f), s.Studying), new("school.queue", "clock", Domains.Mid, s.Waiting), new("school.far", "cross", Domains.Bad, s.OutOfReach))],
            };
        }
        var (near, far) = (0, 0);
        foreach (var b in Standing(w))
            if (Shared.SchoolingNeeded(b.Industry) != Schooling.None) _ = w.CampusNear(b) ? near++ : far++;
        return
        [
            new("edu.level", "university", w.Population > 0 ? Pct(w.Education) : "–", "stat.edu") { Bars = [Graded("taught", People, Dwellings(w).Select(b => (b.Education, b.Occupants)))] },
            School("edu.school1", "school1", Schooling.Elementary, "stat.seats1"),
            School("edu.school2", "school2", Schooling.HighSchool, "stat.seats2"),
            School("edu.campus", "university", Schooling.University, "stat.seats3", Bar(Buildings, new("campus.near", "zoneI", Domains.Boon.Lightened(0.15f), near), new("campus.far", "zoneI", Neutral, far))),
        ];
    }

    /// <summary>Residents by whether they live within reach.</summary>
    private static (ViewBar Bar, string Share) Reach(string words, string icon, SimWorld w, Func<Building, bool> near)
    {
        var (yes, no) = (0L, 0L);
        foreach (var b in Dwellings(w)) _ = near(b) ? yes += b.Occupants : no += b.Occupants;
        return (Bar(People, new(words + ".near", icon, Domains.Boon.Lightened(0.15f), yes), new(words + ".far", "walk", Neutral, no)), Share(yes, yes + no));
    }

    private static ViewFigures[] Parks(SimWorld w)
    {
        var (inside, room, yesterday) = (0, 0, 0);
        var pillars = new List<Pillar>();
        foreach (var b in w.Buildings)
        {
            if (b is null || !Specs.IsPark(b.Kind)) continue;
            var full = Specs.ParkCapacity(b.Kind);
            (inside, room, yesterday) = (inside + b.VisitorsNow, room + full, yesterday + b.VisitorsYesterday);
            pillars.Add(new($"{L10n.T(b.Kind.ToString())}  {Count(b.VisitorsNow)} / {Count(full)}", b.VisitorsNow / (float)full, b.VisitorsNow >= full ? Domains.CrowdBar : Domains.ParkBar));
        }
        var (bar, share) = Reach("park", "parkL", w, b => w.ParkBonusAt(b.Cell) > 0);
        return
        [
            new("parks.reach", "parkL", share, "park.near") { Bars = [bar], Chips = [("people", "stat.outShare", w.Population > 0 ? Pct(w.OutShare) : "–")] },
            LandValue("parks.value", [.. Standing(w)]),
            new("parks.visitors", "people", $"{Count(inside)} / {Count(room)}", "park.inside") { Pillars = Highest(pillars), Limit = 1, Chips = [("clock", "stat.visitors", Count(yesterday))] },
            new("parks.traffic", "car", Count(w.VisitorCarsOut), "stat.visitorCars"),
        ];
    }

    private static List<Pillar> Highest(List<Pillar> all) => [.. all.OrderByDescending(p => p.High).Take(MostPillars)];

    /// <summary>A queue at every stop, on one scale with what a single vehicle takes.</summary>
    private static (List<Pillar> Pillars, float Limit) Queues(List<int> waiting, int takes, Color color)
    {
        var most = Math.Max(takes, waiting.Count > 0 ? waiting.Max() : 0);
        return (Highest([.. waiting.Select(n => new Pillar(string.Format(L10n.T("unit.people"), Count(n)), n / (float)most, n > takes ? Domains.CrowdBar : color))]), takes / (float)most);
    }

    /// <summary>Cells from which one can walk to any of these.</summary>
    private static bool[] Around(IEnumerable<(Int2 At, int Size)> places, int radius)
    {
        var near = new bool[Grid.CellCount];
        foreach (var (at, size) in places)
            for (var y = at.Y - radius; y < at.Y + size + radius; y++)
            for (var x = at.X - radius; x < at.X + size + radius; x++)
                if (Grid.InBounds(new Int2(x, y))) near[Grid.Index(x, y)] = true;
        return near;
    }

    private static ViewFigures[] Metro(SimWorld w)
    {
        var stations = w.Buildings.Where(b => b is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal }).Select(b => b!).ToList();
        var near = Around(stations.Where(b => b.Kind == BuildingKind.MetroStation).Select(b => (b.Cell, b.Size)), MetroNetwork.WalkRadiusCells);
        var (reach, share) = Reach("walk", "metro", w, b => near[Grid.Index(b.Cell)]);
        var color = Domains.MetroBar;
        var (queues, limit) = Queues([.. stations.Select(b => w.Metro.Waiting(b.Id))], MetroNetwork.TrainCapacity, color);
        var boarded = stations.Select(b => Math.Max(b.BoardedToday, b.BoardedYesterday)).ToList();
        var most = Math.Max(1, boarded.Count > 0 ? boarded.Max() : 0);
        var (raised, plain) = (0, 0);
        foreach (var b in Standing(w)) _ = w.StationBonusAt(b.Cell) > 0 ? raised++ : plain++;
        return
        [
            new("metro.lines", "metroLine", share, "walk.near")
            {
                Bars = [reach, Bar("unit.trips", [.. w.Metro.Lines.Select(l => new Slice("line.title.metro", "metro", Palette.MetroLine(l.Color), l.RidersToday))])],
                Chips = [("people", "stat.riders", Count(w.Metro.RidersToday)), ("metroLine", "stat.lines", w.Metro.Lines.Count.ToString()), ("metro", "stat.trains", w.Metro.TotalTrains.ToString())],
            },
            new("metro.value", "coin", Share(raised, raised + plain), "station.near") { Bars = [Bar(Buildings, new("station.near", "arrowUp", Domains.Boon.Lightened(0.15f), raised), new("station.far", "minus", Neutral, plain))] },
            new("metro.waiting", "clock", Count(w.Metro.WaitingTotal), "stat.waiting") { Pillars = queues, Limit = limit },
            new("metro.boarded", "people", Count(boarded.Sum()), "view.metro.boarded")
            {
                Pillars = Highest([.. boarded.Select(n => new Pillar(string.Format(L10n.T("unit.people"), Count(n)), n / (float)most, color))]),
            },
        ];
    }

    private static ViewFigures[] Bus(SimWorld w)
    {
        var stops = w.Buses.Stops.Values.Where(s => !w.Buses.IsOutside(s.Cell)).ToList();
        var near = Around(stops.Select(s => (Grid.FromIndex(s.Cell), 1)), BusNetwork.WalkRadiusCells);
        var (reach, share) = Reach("walk", "busStop", w, b => near[Grid.Index(b.Cell)]);
        var (queues, limit) = Queues([.. stops.Select(s => s.Waiting)], BusNetwork.Capacity, Domains.BusBar);
        return
        [
            new("bus.routes", "busLine", share, "walk.near")
            {
                Bars = [reach, Bar("unit.trips", [.. w.Buses.Lines.Select(l => new Slice("line.title.bus", "bus", Palette.BusLine(l.Color), l.RidersToday))])],
                Chips = [("people", "stat.riders", Count(w.Buses.RidersToday)), ("bus", "stat.buses", w.Buses.TotalBuses.ToString())],
            },
            new("bus.waiting", "clock", Count(w.Buses.Stops.Values.Sum(s => s.Waiting)), "stat.waiting") { Pillars = queues, Limit = limit },
        ];
    }

    private static ViewFigures Parking(SimWorld w)
    {
        int spaces = 0, taken = 0, missing = 0, near = 0, shy = 0, far = 0;
        foreach (var b in w.Buildings)
        {
            if (b is null) continue;
            var lacks = w.SpacesShort(b.Id);
            missing += lacks;
            if (Specs.IsCarPark(b.Kind) && w.ParkingOf(b.Id) is var lot) (spaces, taken) = (spaces + lot.Spaces, taken + lot.Taken);
            if (b is { Kind: BuildingKind.Zoned, Abandoned: false }) _ = lacks > 0 ? shy++ : w.FreeNear(b.Id) is not null ? near++ : far++;
        }
        return new("parking.reach", "parking", $"{Count(taken)} / {Count(spaces)}", "stat.spaces")
        {
            Bars =
            [
                Bar("unit.spaces", new("space.taken", "car", Palette.Parking, taken), new("space.free", "parking", Palette.Parking.Lerp(Colors.White, 0.65f), spaces - taken)),
                Bar(Buildings, new("key.parkReach", "parking", Palette.Parking, near), new("key.parkShort", "car", Domains.SpacesTone(12), shy), new("space.far", "minus", Neutral, far)),
            ],
            Chips = missing > 0 ? [("cross", "stat.spacesShort", Count(missing))] : [],
        };
    }

    private static ViewFigures Events(SimWorld w)
    {
        var on = w.Crowd.Running is not null;
        return new("events.venues", "event", on ? $"{Count(w.Crowd.Admitted)} / {Count(w.Crowd.Planned)}" : "", "stat.event.in")
        {
            Bars = on ? [Bar(People, new("guest.in", "tickOn", Domains.Good, w.Crowd.Admitted), new("guest.coming", "walk", Neutral, w.Crowd.Planned - w.Crowd.Admitted - w.Crowd.Missed), new("guest.missed", "cross", Domains.Bad, w.Crowd.Missed))] : [],
            Chips = [("event", "stat.event.booked", w.Bookings.Booked.Count.ToString()), ("coin", "stat.event.takings", Count(w.Budget.LastEvents))],
        };
    }
}
