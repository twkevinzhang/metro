using System.Text.Json;
using OpenCity.Sim;

namespace OpenCity.Sim.Tests.Transit;

public class MetroLineTests
{
    private static readonly Int2 A = new(10, 10), B = new(20, 10), C = new(30, 10), D = new(20, 20);

    private static SimWorld World(params Int2[] stations)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 20_000_000;
        w.StreetBy(stations);
        foreach (var s in stations) Assert.True(w.PlaceStation(s));
        return w;
    }

    private const int Day = 1440 * SimClock.TicksPerGameMinute;
    private const int NewTrains = MetroNetwork.DefaultTrains * MetroNetwork.TrainCost;

    private static Building St(SimWorld w, Int2 c) => w.BuildingOn(c)!;

    /// <summary>Someone who walks into the station at <paramref name="from"/> bound for the one at <paramref name="to"/> (nobody real: the arrival is ignored).</summary>
    private static void Rider(SimWorld w, Int2 from, Int2 to) =>
        w.StartMetroTrip(w.People.Token(0), Grid.Index(from), Grid.Index(to), St(w, from).Id, St(w, to).Id, w.Clock.PhysicsSeconds);

    private static void Run(SimWorld w, int ticks)
    {
        for (var i = 0; i < ticks; i++) w.Step();
    }

    private static int MaxLoad(SimWorld w, int ticks)
    {
        var max = 0;
        var trains = new List<MetroTrainView>();
        for (var i = 0; i < ticks; i++)
        {
            w.Step();
            w.SnapshotTrains(trains);
            foreach (var t in trains) max = Math.Max(max, t.Riders);
        }
        return max;
    }

    [Fact]
    public void Create_ChargesPerCell_AndSharedTunnelsOnlyOnce()
    {
        var w = World(A, B, C, D);
        Assert.Equal(20 * MetroNetwork.LineCostPerCell + NewTrains, w.QuoteMetroLine([A, B, C], false));
        var before = w.Budget.Money;
        Assert.True(w.CreateMetroLine([A, B, C], false));
        Assert.Equal(before - 20 * MetroNetwork.LineCostPerCell - NewTrains, w.Budget.Money);
        var line = Assert.Single(w.Metro.Lines);
        Assert.Equal([St(w, A).Id, St(w, B).Id, St(w, C).Id], line.Stations);
        Assert.False(line.Loop);
        Assert.Equal(MetroNetwork.DefaultTrains, line.Trains);
        Assert.Equal(MetroNetwork.DefaultTrains, w.TrainsOut);

        // B–C is already dug: only C–D is new
        Assert.Equal(20 * MetroNetwork.LineCostPerCell + NewTrains, w.QuoteMetroLine([B, C, D], false));
        // closing the loop adds D–B
        Assert.Equal(30 * MetroNetwork.LineCostPerCell + NewTrains, w.QuoteMetroLine([B, C, D], true));
        Assert.Equal(NewTrains, w.QuoteMetroLine([C, B, A], false));
        before = w.Budget.Money;
        Assert.True(w.CreateMetroLine([B, C, D, B], false));
        Assert.True(w.Metro.Lines[1].Loop);
        Assert.Equal(3, w.Metro.Lines[1].Stations.Count);
        Assert.Equal(before - 30 * MetroNetwork.LineCostPerCell - NewTrains, w.Budget.Money);
        Assert.NotEqual(w.Metro.Lines[0].Color, w.Metro.Lines[1].Color);
    }

    [Fact]
    public void Create_RejectsBadLines_NoMoney_AndTooManyLines()
    {
        var w = World(A, B, C);
        Assert.False(w.CreateMetroLine([A], false));
        Assert.False(w.CreateMetroLine([A, A], false));
        Assert.False(w.CreateMetroLine([A, new(11, 11)], false));
        Assert.Equal(0, w.QuoteMetroLine([A, new(11, 11)], false));
        Assert.Equal(0, w.QuoteMetroLine([A], true));
        w.Budget.Money = 10;
        Assert.False(w.CreateMetroLine([A, B], false));
        Assert.Empty(w.Metro.Lines);
        w.Budget.Money = 20_000_000;
        for (var i = 0; i < MetroNetwork.MaxLines; i++) Assert.True(w.CreateMetroLine([A, B, C], false));
        Assert.Equal(Enumerable.Range(0, MetroNetwork.MaxLines), w.Metro.Lines.Select(l => l.Color).Order());
        Assert.False(w.CreateMetroLine([A, B, C], false));
    }

    [Fact]
    public void OldConnect_MakesATwoStationLine()
    {
        var w = World(A, B);
        Assert.True(w.ConnectMetro(A, B));
        var line = Assert.Single(w.Metro.Lines);
        Assert.Equal(2, line.Stations.Count);
        Assert.False(line.Loop);
        Assert.False(w.ConnectMetro(B, A));
    }

    [Fact]
    public void Train_CarriesRider_FromAToC_ThroughB()
    {
        var w = World(A, B, C);
        w.CreateMetroLine([A, B, C], false);
        var line = w.Metro.Lines[0];
        Rider(w, A, C);
        Run(w, 1);
        Assert.Equal(1, w.Metro.Waiting(St(w, A).Id));
        Assert.Equal(1, w.Metro.Waiting(St(w, A).Id, line.Id));
        Assert.Equal(1, line.Waiting);
        Assert.Equal(1, w.Metro.WaitingTotal);

        Assert.Equal(1, MaxLoad(w, 2000));
        Assert.Equal(0, w.MetroTripsInProgress);
        Assert.Equal(0, line.Waiting);
        Assert.Equal(1, w.Metro.RidersToday);
        Assert.Equal(1, line.RidersToday);
        Assert.Equal(1, St(w, A).BoardedToday);
        Assert.Equal(0, St(w, B).BoardedToday);
        Assert.True(line.PeakLoadToday > 0 && line.AvgLoadToday > 0);
        Assert.Equal(0, w.MetroRidersGaveUp);
    }

    [Fact]
    public void FullTrain_LeavesTheRestWaiting()
    {
        var w = World(A, B);
        w.CreateMetroLine([A, B], false);
        var line = w.Metro.Lines[0];
        w.SetMetroTrains(line.Id, 1);
        Run(w, 20);
        for (var i = 0; i < MetroNetwork.TrainCapacity + 20; i++) Rider(w, A, B);
        var max = 0;
        var trains = new List<MetroTrainView>();
        for (var i = 0; i < 5000 && max == 0; i++)
        {
            w.Step();
            w.SnapshotTrains(trains);
            max = trains.Max(t => t.Riders);
        }
        Assert.Equal(MetroNetwork.TrainCapacity, max);
        Assert.Equal(20, w.Metro.Waiting(St(w, A).Id));
        Assert.Equal(20, line.Waiting);
        Assert.Equal(1f, line.PeakLoadToday);

        // the next time round takes the rest
        Run(w, 1000);
        Assert.Equal(0, w.MetroTripsInProgress);
        Assert.Equal(MetroNetwork.TrainCapacity + 20, w.Metro.RidersToday);
        Assert.Equal(0, w.MetroRidersGaveUp);
    }

    [Fact]
    public void Rider_Transfers_WhereTwoLinesMeet()
    {
        var w = World(A, B, D);
        w.CreateMetroLine([A, B], false);
        w.CreateMetroLine([B, D], false);
        Rider(w, A, D);
        Run(w, 3000);
        Assert.Equal(0, w.MetroTripsInProgress);
        // one trip and one fare, a boarding on each line
        Assert.Equal(1, w.Metro.RidersToday);
        Assert.Equal(1, w.Metro.Lines[0].RidersToday);
        Assert.Equal(1, w.Metro.Lines[1].RidersToday);
        Assert.Equal(1, St(w, A).BoardedToday);
        Assert.Equal(1, St(w, B).BoardedToday);
        Assert.Equal(0, w.MetroRidersGaveUp);
    }

    [Fact]
    public void Rider_GivesUp_AfterMaxWait()
    {
        // one train on a very long line: it has just left and will not be back in time
        Int2 far = new(155, 10);
        var w = World(A, far);
        w.CreateMetroLine([A, far], false);
        var line = w.Metro.Lines[0];
        w.SetMetroTrains(line.Id, 1);
        Assert.True(w.Metro.HeadwayMinutes(line) > MetroNetwork.MaxWaitMinutes);
        var trains = new List<MetroTrainView>();
        for (var i = 0; i < 5000; i++)
        {
            w.Step();
            w.SnapshotTrains(trains);
            if (trains is [{ AtStation: false, Heading: > -0.01f and < 0.01f }]) break;
        }
        Assert.False(Assert.Single(trains).AtStation);
        Rider(w, A, far);
        Run(w, (MetroNetwork.MaxWaitMinutes - 1) * SimClock.TicksPerGameMinute);
        Assert.Equal(1, line.Waiting);
        Assert.Equal(0, w.MetroRidersGaveUp);
        Run(w, 3 * SimClock.TicksPerGameMinute);
        Assert.Equal(1, w.MetroRidersGaveUp);
        Assert.Equal(0, line.Waiting);
        Assert.Equal(0, w.Metro.WaitingTotal);
        Assert.Equal(0, w.Metro.RidersToday);
        Assert.Equal(0, w.MetroTripsInProgress);
    }

    [Fact]
    public void DeletingAStation_ShortensOrDeletesItsLines()
    {
        var w = World(A, B, C, D);
        w.CreateMetroLine([A, B, C], false);
        w.CreateMetroLine([A, B, C, D], true);
        w.CreateMetroLine([B, D], false);
        Rider(w, B, D);
        Rider(w, A, B);
        Run(w, 1);
        w.Bulldoze(B, B);
        Assert.Equal(2, w.Metro.Lines.Count);
        Assert.Equal([St(w, A).Id, St(w, C).Id], w.Metro.Lines[0].Stations);
        Assert.Equal([St(w, A).Id, St(w, C).Id, St(w, D).Id], w.Metro.Lines[1].Stations);
        Assert.True(w.Metro.Lines[1].Loop);
        Assert.Equal(w.Metro.TotalTrains, w.TrainsOut);
        Assert.Equal(0, w.Metro.WaitingTotal);
        Assert.Equal(0, w.Metro.Lines.Sum(l => l.Waiting));
        Run(w, 2000);
        Assert.Equal(0, w.MetroTripsInProgress);

        w.Bulldoze(A, A);
        Assert.Equal([St(w, C).Id, St(w, D).Id], Assert.Single(w.Metro.Lines).Stations);
        Assert.False(w.Metro.Lines[0].Loop);
        w.Bulldoze(D, D);
        Assert.Empty(w.Metro.Lines);
        Assert.Equal(0, w.TrainsOut);
        Run(w, 500);
    }

    [Fact]
    public void Trains_SetCount_Headway_AndDeleteLine()
    {
        var w = World(A, B, C);
        w.CreateMetroLine([A, B, C], false);
        var line = w.Metro.Lines[0];
        var two = w.Metro.HeadwayMinutes(line);
        w.SetMetroTrains(line.Id, 4);
        Assert.Equal(4, w.Metro.TotalTrains);
        Assert.Equal(4, w.TrainsOut);
        Assert.Equal(two / 2, w.Metro.HeadwayMinutes(line), 3);
        w.SetMetroTrains(line.Id, 99);
        Assert.Equal(MetroNetwork.MaxTrains, line.Trains);
        w.SetMetroTrains(line.Id, 0);
        Assert.Equal(MetroNetwork.MinTrains, line.Trains);
        Run(w, 1000);
        Assert.Equal(1, w.TrainsOut);

        Rider(w, A, C);
        Run(w, 1);
        var version = w.Metro.Version;
        w.DeleteMetroLine(line.Id);
        Assert.NotEqual(version, w.Metro.Version);
        Assert.Empty(w.Metro.Lines);
        Assert.Null(w.Metro.Line(line.Id));
        Assert.Equal(0, w.TrainsOut);
        Assert.Equal(0, w.Metro.WaitingTotal);
        Run(w, 500);
        Assert.Equal(0, w.MetroTripsInProgress);
    }

    [Fact]
    public void Trains_RunBackAndForth_OrRoundTheLoop_BetweenStationCentres()
    {
        var w = World(A, B, C);
        w.CreateMetroLine([A, B, C], false);
        w.SetMetroTrains(w.Metro.Lines[0].Id, 1);
        w.CreateMetroLine([A, B, C], true);
        w.SetMetroTrains(w.Metro.Lines[1].Id, 1);
        // the trains taken off leave at their next station
        Run(w, 200);
        var trains = new List<MetroTrainView>();
        float z = (A.Y + 0.5f) * Grid.CellMeters, x0 = (A.X + 0.5f) * Grid.CellMeters, x1 = (C.X + 0.5f) * Grid.CellMeters;
        bool east = false, west = false, loopWest = false, standing = false, moving = false;
        for (var i = 0; i < 3000; i++)
        {
            w.Step();
            w.SnapshotTrains(trains);
            Assert.Equal(2, trains.Count);
            foreach (var t in trains)
            {
                // the loop swings wide to come back
                if (t.Line == w.Metro.Lines[0].Id)
                {
                    Assert.Equal(z, t.Z, 2);
                    Assert.InRange(t.X, x0 - 0.01f, x1 + 0.01f);
                }
                standing |= t.AtStation;
                moving |= !t.AtStation;
                if (t.AtStation) continue;
                var goingEast = MathF.Abs(t.Heading) < 0.01f;
                if (t.Line == w.Metro.Lines[0].Id)
                {
                    east |= goingEast;
                    west |= !goingEast;
                }
                else loopWest |= MathF.Abs(t.Heading) > MathF.PI / 2;
            }
        }
        Assert.True(east && west && loopWest && standing && moving);
    }

    [Fact]
    public void Day_RollsStatisticsOver_AndChargesTrainUpkeep()
    {
        var w = World(A, B);
        var plain = World(A, B);
        w.CreateMetroLine([A, B], false);
        var line = w.Metro.Lines[0];
        w.SetMetroTrains(line.Id, 3);
        Rider(w, A, B);
        Run(w, 54_100);
        Run(plain, 54_100);
        Assert.Equal(1, w.Metro.RidersYesterday);
        Assert.Equal(0, w.Metro.RidersToday);
        Assert.Equal(1, line.RidersYesterday);
        Assert.Equal(0, line.RidersToday);
        Assert.True(line.PeakLoadYesterday > 0 && line.AvgLoadYesterday > 0);
        Assert.Equal(1, St(w, A).BoardedYesterday);
        Assert.Equal(0, St(w, A).BoardedToday);
        Assert.Equal(plain.Budget.LastExpense + 3 * MetroNetwork.TrainUpkeep + 10 * MetroNetwork.TunnelUpkeepPerCell, w.Budget.LastExpense);
        Assert.Equal(plain.Budget.LastIncome + MetroNetwork.Fare, w.Budget.LastIncome);
    }

    [Fact]
    public void Station_IsPaidInFull_OrNotBuilt()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = MetroNetwork.StationCost * 3 / 2;
        w.StreetBy(A, B);
        Assert.True(w.PlaceStation(A));
        Assert.Equal(MetroNetwork.StationCost / 2, w.Budget.Money);
        Assert.False(w.PlaceStation(B));
        Assert.Null(w.BuildingOn(B));
        Assert.Equal(MetroNetwork.StationCost / 2, w.Budget.Money);
    }

    [Fact]
    public void AddingTrains_CostsEach_RemovingRefundsNothing()
    {
        var w = World(A, B);
        w.CreateMetroLine([A, B], false);
        var id = w.Metro.Lines[0].Id;
        var before = w.Budget.Money;
        w.SetMetroTrains(id, 4);
        Assert.Equal(before - 2 * MetroNetwork.TrainCost, w.Budget.Money);
        w.SetMetroTrains(id, 1);
        Assert.Equal(before - 2 * MetroNetwork.TrainCost, w.Budget.Money);
        Assert.Equal(1, w.Metro.Lines[0].Trains);
    }

    [Fact]
    public void AddingTrains_WithoutMoney_KeepsTheCount()
    {
        var w = World(A, B);
        w.CreateMetroLine([A, B], false);
        w.Budget.Money = MetroNetwork.TrainCost;
        w.SetMetroTrains(w.Metro.Lines[0].Id, 5);
        Assert.Equal(2, w.Metro.Lines[0].Trains);
        Assert.Equal(MetroNetwork.TrainCost, w.Budget.Money);
    }

    [Fact]
    public void QuotedBreakEven_CountsTheStations_AndMatchesTheLineOnceItRuns()
    {
        var w = World(A, B, C);
        var quoted = w.QuoteMetroLineBreakEven([A, B, C], false);
        Assert.Equal((int)Math.Ceiling((w.QuoteMetroLineDaily([A, B, C], false) + 3 * MetroNetwork.StationUpkeep) / (double)MetroNetwork.Fare), quoted);
        w.CreateMetroLine([A, B, C], false);
        Run(w, Day);
        Assert.Equal(quoted, w.Metro.Lines[0].BreakEvenRiders);
        // stations that already serve a line are not counted again
        Assert.Equal((int)Math.Ceiling(w.QuoteMetroLineDaily([A, B], false) / (double)MetroNetwork.Fare), w.QuoteMetroLineBreakEven([A, B], false));
        Assert.Equal(0, w.QuoteMetroLineBreakEven([A], false));
    }

    [Fact]
    public void MetroLineWorth_IsItsTrainsAndTheTunnelsNoOtherLineUses()
    {
        var w = World(A, B, C);
        w.CreateMetroLine([A, B, C], false);
        var line = w.Metro.Lines[0];
        Assert.Equal(20 * MetroNetwork.LineCostPerCell + 2 * MetroNetwork.TrainCost, w.MetroLineWorth(line.Id));
        w.CreateMetroLine([A, B], false);
        Assert.Equal(10 * MetroNetwork.LineCostPerCell + 2 * MetroNetwork.TrainCost, w.MetroLineWorth(line.Id));
        Assert.Equal(0, w.MetroLineWorth(99));
    }

    [Fact]
    public void CanPlaceStation_SaysNoWhereBuildingWouldFail()
    {
        var w = World(A, B, C);
        Assert.False(w.CanPlaceStation(A));
        Assert.False(w.CanPlaceStation(new(-1, 5)));
        Assert.False(w.CanPlaceStation(A + new Int2(3, 3)));
        w.StreetBy(A + new Int2(3, 3));
        Assert.True(w.CanPlaceStation(A + new Int2(3, 3)));
        Assert.True(w.PlaceStation(A + new Int2(3, 3)));
    }

    [Fact]
    public void DailyUpkeep_IsStationsTunnelsAndTrains_AndSharedTunnelsCountOnce()
    {
        var w = World(A, B, C);
        Run(w, Day);
        Assert.Equal(3 * (MetroNetwork.StationUpkeep + Streets.Upkeep), w.Budget.LastExpense);
        Assert.Equal(20 * MetroNetwork.TunnelUpkeepPerCell + 2 * MetroNetwork.TrainUpkeep, w.QuoteMetroLineDaily([A, B, C], false));
        w.CreateMetroLine([A, B, C], false);
        Assert.Equal(2 * MetroNetwork.TrainUpkeep, w.QuoteMetroLineDaily([A, B], false));
        w.CreateMetroLine([A, B], false);
        Assert.Equal(20, w.Metro.TunnelCells);
        Run(w, Day);
        Assert.Equal(3 * (MetroNetwork.StationUpkeep + Streets.Upkeep) + 20 * MetroNetwork.TunnelUpkeepPerCell + 4 * MetroNetwork.TrainUpkeep, w.Budget.LastExpense);
        // A, B and the tunnel between them are shared by both lines
        var shared = (2 * MetroNetwork.StationUpkeep + 10 * MetroNetwork.TunnelUpkeepPerCell) / 2;
        Assert.Equal(2 * MetroNetwork.TrainUpkeep + shared, w.Metro.Lines[1].CostYesterday);
        Assert.Equal(w.Budget.LastExpense - 3 * Streets.Upkeep, w.Metro.Lines.Sum(l => l.CostYesterday));
    }

    [Fact]
    public void FareGoesToTheLineFirstBoarded()
    {
        var w = World(A, B, D);
        w.CreateMetroLine([A, B], false);
        w.CreateMetroLine([B, D], false);
        Rider(w, A, D);
        Run(w, Day);
        Assert.Equal((1, 1), (w.Metro.Lines[0].RidersYesterday, w.Metro.Lines[1].RidersYesterday));
        Assert.Equal((MetroNetwork.Fare, 0L), (w.Metro.Lines[0].IncomeYesterday, w.Metro.Lines[1].IncomeYesterday));
        var l = w.Metro.Lines[0];
        Assert.InRange((long)l.BreakEvenRiders * MetroNetwork.Fare, l.CostYesterday, l.CostYesterday + MetroNetwork.Fare - 1);
    }

    [Fact]
    public void BondedLine_LeavesCashAlone_AndTheDebtOutlivesTheLine()
    {
        var w = World(A, B);
        w.Budget.LastIncome = 100_000;
        var before = w.Budget.Money;
        var cost = w.QuoteMetroLine([A, B], false);
        Assert.True(w.CreateMetroLine([A, B], false, bond: true));
        Assert.Equal(before, w.Budget.Money);
        Assert.Equal(Budget.BondPayment(cost), w.Budget.BondDaily);
        w.DeleteMetroLine(w.Metro.Lines[0].Id);
        Assert.Equal(Budget.BondPayment(cost), w.Budget.BondDaily);
        Assert.Equal(before, w.Budget.Money);
    }

    [Fact]
    public void Bond_WithNoIncome_BuildsNothing()
    {
        var w = World(A, B);
        w.CreateMetroLine([A, B], false);
        w.Budget.LastIncome = 0;
        Assert.False(w.CreateMetroLine([A, B], false, bond: true));
        Assert.False(w.StreetBy(C).PlaceStation(C, bond: true));
        w.SetMetroTrains(w.Metro.Lines[0].Id, 5, bond: true);
        Assert.Single(w.Metro.Lines);
        Assert.Equal(2, w.Metro.Lines[0].Trains);
        Assert.Null(w.BuildingOn(C));
        Assert.Empty(w.Budget.Bonds);
    }

    [Fact]
    public void LoadedLine_IsNotChargedAgain_ButPaysUpkeep()
    {
        var w = World(A, B);
        w.CreateMetroLine([A, B], false);
        var r = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(w.Budget.Money, r.Budget.Money);
        Run(r, Day);
        Assert.Equal(2 * (MetroNetwork.StationUpkeep + Streets.Upkeep) + 10 * MetroNetwork.TunnelUpkeepPerCell + 2 * MetroNetwork.TrainUpkeep, r.Budget.LastExpense);
    }

    [Fact]
    public void SaveLoad_KeepsLines()
    {
        var w = World(A, B, C, D);
        w.CreateMetroLine([A, B, C, D], true);
        w.CreateMetroLine([D, B], false);
        w.SetMetroTrains(w.Metro.Lines[0].Id, 5);
        w.DeleteMetroLine(w.Metro.Lines[0].Id);
        w.CreateMetroLine([A, B, C, D], true);
        w.SetMetroTrains(w.Metro.Lines[1].Id, 5);
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var l = SaveGame.Load(ms);
        Assert.Equal(2, l.Metro.Lines.Count);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(w.Metro.Lines[i].Stations, l.Metro.Lines[i].Stations);
            Assert.Equal(w.Metro.Lines[i].Loop, l.Metro.Lines[i].Loop);
            Assert.Equal(w.Metro.Lines[i].Trains, l.Metro.Lines[i].Trains);
            Assert.Equal(w.Metro.Lines[i].Color, l.Metro.Lines[i].Color);
        }
        Assert.Equal(7, l.TrainsOut);
        Rider(l, A, D);
        Run(l, 3000);
        Assert.Equal(1, l.Metro.RidersToday);
    }

    [Fact]
    public void OldSave_StationPairs_BecomeTwoStationLines()
    {
        var w = World(A, B, C);
        var d = SaveGame.Capture(w);
        d.Metro = null;
        d.MetroLines = [[St(w, A).Id, St(w, B).Id], [St(w, B).Id, St(w, C).Id], [St(w, C).Id, 9999]];
        var l = SaveGame.Load(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(d)));
        Assert.Equal(2, l.Metro.Lines.Count);
        Assert.All(l.Metro.Lines, x =>
        {
            Assert.Equal(2, x.Stations.Count);
            Assert.False(x.Loop);
            Assert.Equal(MetroNetwork.DefaultTrains, x.Trains);
        });
        Assert.Equal([St(l, B).Id, St(l, C).Id], l.Metro.Lines[1].Stations);
        Assert.NotEqual(l.Metro.Lines[0].Color, l.Metro.Lines[1].Color);
        Rider(l, A, C);
        Run(l, 3000);
        Assert.Equal(1, l.Metro.RidersToday);
        Assert.Equal(1, St(l, B).BoardedToday);
    }

    [Fact]
    public void DemoCity_HasAMetroLineThroughFourStations()
    {
        var w = DemoCity.Create(3);
        Assert.Equal(4, w.Buildings.Count(b => b is { Kind: BuildingKind.MetroStation }));
        var line = Assert.Single(w.Metro.Lines);
        Assert.Equal(4, line.Stations.Count);
        Assert.Equal(2, line.Trains);
        Assert.Equal(2, w.TrainsOut);
        Assert.All(line.Stations, s => Assert.True(w.Buildings[s]!.AccessCell >= 0));
        Assert.True(w.Buildings[line.Stations[0]]!.Cell.X < w.Buildings[line.Stations[^1]]!.Cell.X);
    }
}
