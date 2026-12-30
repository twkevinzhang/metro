using System.Text.Json;

namespace OpenCity.Sim.Tests.City;

/// <summary>What the player did last can be taken back: the city is laid out as before, but time goes on and nothing that was paid is returned.</summary>
public class UndoTests
{
    private const int Y = 80;

    private static SimWorld Town()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.HighwayX + 1, Y), new(70, Y), 4);
        w.PlaceRoad(new(40, Y - 12), new(40, Y + 12), 2);
        w.PlaceRoad(new(55, Y - 12), new(55, Y + 12), 2);
        w.PlaceRoad(new(35, Y + 9), new(65, Y + 9), 2);
        w.Traffic.FixedSignals = true;
        return w;
    }

    /// <summary>All the player can lay out, as it would be saved.</summary>
    private static string Plan(SimWorld w)
    {
        var d = SaveGame.Capture(w);
        return JsonSerializer.Serialize(new
        {
            d.Lanes, d.OneWay, d.Zones, d.LowDensity, d.Industry, d.Highway, d.BusLanes, d.Arterials, d.Interchanges, d.InterchangeKinds, d.Roundabouts, d.Decks, d.Ramps,
            Stops = d.BusStops!.Order(), d.Crosswalks, d.NoCrosswalks, d.Walkways, d.Footbridges,
            Buses = d.BusLines!.OrderBy(l => l.Color), Metro = d.Metro!.OrderBy(l => l.Color).Select(l => new { Stations = l.Stations.Select(s => w.Buildings[s]!.Cell.ToString()), l.Loop, l.Trains, l.Color }),
            Buildings = d.Buildings.OrderBy(b => (b.Y, b.X)).Select(b => new { b.X, b.Y, b.Size, b.Kind, b.Zone, b.Level, b.Low, b.Seed, b.Coaches, b.RushCoaches, b.Door }),
        });
    }

    /// <summary>Does it, checks that it did something, and takes it back.</summary>
    private static void ThereAndBack(SimWorld w, ISimCommand c)
    {
        var plan = Plan(w);
        w.Obey(c);
        Assert.NotEqual(plan, Plan(w));
        var money = w.Budget.Money;
        w.Obey(new Undo());
        Assert.Equal(plan, Plan(w));
        Assert.Equal(money, w.Budget.Money);
        for (var i = 0; i < 200; i++) w.Step();
    }

    public static TheoryData<ISimCommand> Roadworks => new()
    {
        new PlaceRoad(new(45, Y + 5), new(60, Y + 5), 4),
        new PlaceRoad(new(30, Y), new(60, Y), 6),
        new PlaceWalkway(new(55, Y + 1), new(55, Y + 7)),
        new ToggleFootbridge(new(47, Y)),
        new PlaceOneWay(new(41, Y), new(54, Y), false),
        new PlaceOneWay(new(47, Y), new(47, Y), false),
        new PlaceDeck(new(30, Y + 4), new(65, Y + 4), 4),
        new PlaceRoundabout(new(40, Y + 9), RoundaboutSize.Small),
        new PlaceRoundabout(new(55, Y), RoundaboutSize.Large),
        new PlaceInterchange(new(SimWorld.HighwayX, Y), InterchangeKind.Diamond),
        new PlaceInterchange(new(55, Y), InterchangeKind.Cloverleaf),
        new PaintBusLane(new(41, Y), new(54, Y), true),
        new SetArterial(new(39, Y), new(56, Y)),
        new ToggleCrosswalk(new(47, Y)),
        new ToggleBusStop(new(44, Y)),
        new Bulldoze(new(38, Y - 3), new(57, Y + 3)),
        new Together(new PlaceRoad(new(45, Y + 5), new(60, Y + 5), 2), new PlaceRoad(new(60, Y + 5), new(60, Y + 9), 2)),
    };

    [Theory, MemberData(nameof(Roadworks))]
    public void Roadworks_AreTakenBack(ISimCommand works) => ThereAndBack(Town(), works);

    [Theory, InlineData(BuildingKind.SmallPark), InlineData(BuildingKind.CoachTerminal), InlineData(BuildingKind.CarPark)]
    public void ABuildingThatStandsAgain_HasAllItsDoors(BuildingKind kind)
    {
        var w = Town();
        var size = Specs.Size(kind);
        var at = new Int2(41, Y - size);
        w.PlaceRoad(new(41, Y - size - 1), new(54, Y - size - 1), 2);
        Assert.True(w.PlaceUtility(at, kind));
        var doors = w.BuildingOn(at)!.Doors;
        Assert.True(doors.Length > 1);

        // the building alone, then a street with it
        w.Obey(new Bulldoze(at, at));
        Assert.Null(w.BuildingOn(at));
        w.Obey(new Undo());
        Assert.Equal(doors, w.BuildingOn(at)!.Doors);
        w.Obey(new Bulldoze(new(41, Y - size - 1), new(54, Y - size)));
        Assert.Null(w.BuildingOn(at));
        w.Obey(new Undo());
        Assert.Equal(doors, w.BuildingOn(at)!.Doors);
        // only a street at one of its doors
        w.Obey(new Bulldoze(new(41, Y - size - 1), new(54, Y - size - 1)));
        Assert.True(w.BuildingOn(at)!.Doors.Length < doors.Length);
        w.Obey(new Undo());
        // a car park and a terminal keep the main door they have moved to
        Assert.Equal(doors.OrderBy(d => d.Side), w.BuildingOn(at)!.Doors.OrderBy(d => d.Side));
    }

    [Fact]
    public void RampsInterchangesAndRoundabouts_StandAgain_AfterTheBulldozer()
    {
        var w = Town();
        w.PlaceDeck(new(30, Y), new(60, Y), 4);
        w.Obey(new PlaceRamp(new(42, Y), Dir4.E, false));
        Assert.True(w.PlaceRoundabout(new(55, Y + 9), RoundaboutSize.Small));
        Assert.True(w.PlaceInterchange(new(SimWorld.HighwayX, Y), InterchangeKind.Diamond));
        Assert.NotEmpty(w.Roads.Ramps);
        ThereAndBack(w, new Bulldoze(new(SimWorld.HighwayX - 8, Y - 8), new(70, Y + 13)));
    }

    [Fact]
    public void LandAndBuildings_ComeBack_WithoutThePeople()
    {
        var w = Town();
        w.PaintZone(new(41, Y + 1), new(54, Y + 1), ZoneType.Residential);
        w.PaintIndustry(new(41, Y - 1), new(54, Y - 1), IndustryKind.Logistics);
        var home = w.Build(new(45, Y + 1));
        home.Level = 3;
        w.PlaceUtility(new(56, Y + 1), BuildingKind.CoachTerminal);
        Assert.True(w.PlaceUtility(new(52, Y + 1), BuildingKind.ElementarySchool));
        w.SetCoaches(w.BuildingOn(new(56, Y + 1))!.Id, 9);

        ThereAndBack(w, new Bulldoze(new(41, Y - 1), new(58, Y + 3)));
        ThereAndBack(w, new PaintZone(new(43, Y + 1), new(47, Y + 1), ZoneType.Commercial));
        ThereAndBack(w, new PaintIndustry(new(43, Y - 1), new(47, Y + 1), IndustryKind.Electronics));
        ThereAndBack(w, new PlaceUtility(new(45, Y + 1), BuildingKind.PoliceStation));
        ThereAndBack(w, new MoveBuilding(w.BuildingOn(new(52, Y + 1))!.Id, new(44, Y + 1)));
        ThereAndBack(w, new MoveBuilding(w.BuildingOn(new(56, Y + 1))!.Id, new(56, Y - 2)));
        ThereAndBack(w, new SetCoaches(w.BuildingOn(new(56, Y + 1))!.Id, 3));
        w.SetRushCoaches(w.BuildingOn(new(56, Y + 1))!.Id, 12);
        ThereAndBack(w, new SetRushCoaches(w.BuildingOn(new(56, Y + 1))!.Id, 10));
        ThereAndBack(w, new SetCoaches(w.BuildingOn(new(56, Y + 1))!.Id, 15));
        ThereAndBack(w, new Bulldoze(new(56, Y + 1), new(57, Y + 2)));
        Assert.Equal(3, w.BuildingOn(new(45, Y + 1))!.Level);
        Assert.Equal(0, w.BuildingOn(new(45, Y + 1))!.Occupants);
    }

    [Fact]
    public void WhatGrewOnTheLand_GoesWithTheZoning()
    {
        var w = Town();
        w.Obey(new PaintZone(new(41, Y + 1), new(54, Y + 1), ZoneType.Residential));
        w.Build(new(45, Y + 1));
        w.Obey(new Undo());
        Assert.Null(w.BuildingOn(new(45, Y + 1)));
        Assert.Equal(ZoneType.None, w.Zones[Grid.Index(new(45, Y + 1))]);
    }

    [Fact]
    public void Lines_RunAsBefore()
    {
        var w = Town();
        w.PlaceUtility(new(56, Y + 1), BuildingKind.BusDepot);
        Int2[] stops = [new(43, Y), new(50, Y), new(60, Y)], stations = [new(42, Y + 1), new(50, Y + 1), new(60, Y + 1), new(66, Y + 1)];
        foreach (var s in stops) w.ToggleBusStop(s);
        foreach (var s in stations) w.PlaceStation(s);
        ThereAndBack(w, new CreateBusLine(stops, false));
        ThereAndBack(w, new CreateMetroLine(stations[..3], false));
        w.CreateBusLine(stops, false);
        w.CreateMetroLine(stations[..3], false);
        w.CreateMetroLine([stations[0], stations[3]], false);
        var (bus, rail, other) = (w.Buses.Lines[0].Id, w.Metro.Lines[0].Id, w.Metro.Lines[1].Id);

        ThereAndBack(w, new SetLineBuses(bus, 9));
        ThereAndBack(w, new SetLineRushBuses(bus, 9));
        w.SetLineRushBuses(bus, 7);
        // the number for the rush hours goes up with the other one, and comes back down with it
        ThereAndBack(w, new SetLineBuses(bus, 9));
        ThereAndBack(w, new ToggleBusStop(stops[2]));
        ThereAndBack(w, new ToggleBusStop(stops[1]));
        ThereAndBack(w, new ToggleBusStop(new(46, Y)));
        ThereAndBack(w, new Bulldoze(stops[1], stops[1]));
        ThereAndBack(w, new SetMetroTrains(rail, 7));
        ThereAndBack(w, new ExtendMetroLine(rail, [stations[2], stations[3]]));
        ThereAndBack(w, new MoveBuilding(w.BuildingOn(stations[1])!.Id, new(50, Y - 1)));
        ThereAndBack(w, new Bulldoze(stations[1], stations[1]));
        // a line the step had nothing to do with was left alone
        Assert.NotNull(w.Metro.Line(rail));
        Assert.NotNull(w.Buses.Line(bus));
        ThereAndBack(w, new DeleteMetroLine(rail));
        Assert.NotNull(w.Metro.Line(other));
        ThereAndBack(w, new DeleteBusLine(bus));
    }

    [Fact]
    public void APortal_GoesWithTheLineItWasBuiltFor()
    {
        var w = Town();
        w.PlaceStation(new(60, Y + 1));
        ThereAndBack(w, new CreateMetroLine([new(60, Y + 1), new(Grid.Size - 1, Y + 1)], false));
    }

    [Fact]
    public void StepAfterStep_InTheOrderTheyWereTaken()
    {
        var w = Town();
        var plans = new Stack<string>();
        ISimCommand[] all =
        [
            new PlaceStation(new(42, Y + 1)), new PlaceStation(new(50, Y + 1)), new CreateMetroLine([new(42, Y + 1), new(50, Y + 1)], false),
            // the station is torn down, and whatever is built next has its number
            new Bulldoze(new(42, Y + 1), new(42, Y + 1)), new PlaceUtility(new(56, Y + 1), BuildingKind.PoliceStation), new MoveBuilding(-1, new(56, Y - 2)),
            new PlaceRoundabout(new(40, Y), RoundaboutSize.Large), new Bulldoze(new(38, Y - 3), new(57, Y + 3)),
        ];
        foreach (var c in all)
        {
            plans.Push(Plan(w));
            w.Obey(c is MoveBuilding m ? m with { Id = w.BuildingOn(new(56, Y + 1))!.Id } : c);
        }
        while (plans.Count > 0)
        {
            Assert.True(w.Undo());
            Assert.Equal(plans.Pop(), Plan(w));
        }
        Assert.Null(w.UndoCells);
        Assert.False(w.Undo());
    }

    [Fact]
    public void TrainsThatWereSold_AreBoughtBack()
    {
        var w = Town();
        w.PlaceStation(new(42, Y + 1));
        w.PlaceStation(new(50, Y + 1));
        w.CreateMetroLine([new(42, Y + 1), new(50, Y + 1)], false);
        var line = w.Metro.Lines[0];
        w.SetMetroTrains(line.Id, 6);
        var money = w.Budget.Money;
        w.Obey(new SetMetroTrains(line.Id, 2));
        Assert.True(w.Budget.Money > money);
        w.Budget.Money = 0;
        Assert.False(w.Undo());
        Assert.Equal(2, line.Trains);
        w.Budget.Money = 4 * MetroNetwork.TrainResale;
        Assert.True(w.Undo());
        Assert.Equal((6, 0L), (line.Trains, w.Budget.Money));
    }

    [Fact]
    public void OnlyWhatChangedSomething_IsAStep()
    {
        var w = Town();
        w.Obey(new RepayLoan());
        w.Obey(new PlaceRoad(new(41, Y), new(54, Y), 4));
        w.Budget.Money = 0;
        w.Obey(new PlaceRoad(new(45, Y + 5), new(60, Y + 5), 4));
        Assert.Null(w.UndoCells);
    }

    [Fact]
    public void DraggingASlider_IsOneStep_AndTheOldestAreForgotten()
    {
        var w = Town();
        w.ToggleBusStop(new(43, Y));
        w.ToggleBusStop(new(50, Y));
        w.CreateBusLine([new(43, Y), new(50, Y)], false);
        var line = w.Buses.Lines[0];
        var before = line.Buses;
        for (var n = before + 1; n < before + 5; n++) w.Obey(new SetLineBuses(line.Id, n));
        Assert.True(w.Undo());
        Assert.Equal(before, line.Buses);
        Assert.Null(w.UndoCells);
        for (var n = before + 1; n < before + 5; n++) w.Obey(new SetLineRushBuses(line.Id, n));
        Assert.True(w.Undo());
        Assert.Equal((before, before), (line.Buses, line.RushBuses));
        Assert.Null(w.UndoCells);

        for (var i = 0; i < SimWorld.UndoSteps + 5; i++) w.Obey(new PlaceRoad(new(56 + i % 14, Y + 1 + i / 14 * 2), new(56 + i % 14, Y + 1 + i / 14 * 2), 2));
        for (var i = 0; i < SimWorld.UndoSteps; i++) Assert.True(w.Undo());
        Assert.False(w.Undo());
    }

    [Fact]
    public void WithPeopleOnTheRoads_TheCityGoesOn()
    {
        var w = DemoCity.Create(5, size: 20);
        w.Budget.Money = 5_000_000;
        // into the morning rush
        w.BeginLeap();
        while (w.Clock.MinuteOfDay != 7 * 60 + 30) w.Step();
        w.EndLeap();
        for (var i = 0; i < 600; i++) w.Step();
        var (day, minute, people) = (w.Clock.Day, w.Clock.MinuteOfDay, People());
        Assert.True(w.Traffic.Count > 0);
        var home = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Occupants: > 0 })!;
        var (cell, level, lanes) = (home.Cell, home.Level, w.Roads.Lanes.ToArray());
        w.Obey(new Bulldoze(cell + new Int2(-6, -6), cell + new Int2(6, 6)));
        Assert.True(People() < people);
        for (var i = 0; i < 300; i++) w.Step();
        Assert.True(w.Undo());
        Assert.Equal(lanes, w.Roads.Lanes);
        Assert.Equal((level, 0), (w.BuildingOn(cell)!.Level, w.BuildingOn(cell)!.Occupants));
        for (var i = 0; i < 1500; i++) w.Step();
        // time was not turned back
        Assert.True((w.Clock.Day, w.Clock.MinuteOfDay).CompareTo((day, minute)) > 0);

        int People() => w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).Sum(b => b!.Occupants);
    }
}
