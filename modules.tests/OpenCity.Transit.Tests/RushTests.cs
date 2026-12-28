namespace OpenCity.Sim.Tests.Transit;

/// <summary>More buses in the rush hours: when they come and go, what they cost, and what people reckon with.</summary>
public class RushTests
{
    private const int Y = 10, Morning = 6 * 60, Late = 9 * 60 + 30, Afternoon = 16 * 60, Evening = 19 * 60;
    private static readonly Int2[] Stops = [.. Enumerable.Range(0, 10).Select(i => new Int2(12 + 12 * i, Y))];

    /// <summary>A long street with ten stops and a depot in the middle, and a line up and down it.</summary>
    private static (Town, BusLine) LongLine(int buses, int rush, int minute)
    {
        var t = new Town().At(minute).Street(new(10, Y), new(130, Y), 4);
        t.Build(BuildingKind.BusDepot, new(66, Y + 1), Grid.Index(66, Y));
        var line = t.BusLine(false, Stops);
        Assert.True(t.Buses.SetBuses(line.Id, buses, t.Now));
        Assert.True(t.Buses.SetRushBuses(line.Id, rush, t.Now));
        Assert.Equal((buses, rush), (line.Buses, line.RushBuses));
        return (t, line);
    }

    /// <summary>A way out of the map in the west and a terminal far from it.</summary>
    private static (Town, BusLine) Coaches(int coaches, int rush, int minute)
    {
        var t = new Town().At(minute).Street(new(0, Y), new(60, Y), 4);
        t.Gates.Add(Grid.Index(0, Y));
        var line = t.Buses.Network.CoachesOf(t.Terminal(new(50, Y + 1), Grid.Index(50, Y), coaches))!;
        Assert.True(t.Buses.SetRushBuses(line.Id, rush, t.Now));
        return (t, line);
    }

    private static int RoundMinutes(Town t, BusLine line) => (int)Math.Ceiling(t.Buses.HeadwayMinutes(line, false) * line.Buses);

    private static int Wait(Town t, Int2 from, Int2 to) => t.Board(from, to, RidePlan.ByBus(Grid.Index(from), Grid.Index(to)));

    // ---- when, and for how much ----

    [Fact]
    public void RushHours_BeginAndEndOnTheMinute() =>
        Assert.Equal([false, true, true, false, false, true, true, false], new[] { 359, 360, 569, 570, 959, 960, 1139, 1140 }.Select(BusNetwork.IsRush));

    [Theory]
    [InlineData(3, 12, 600)]
    [InlineData(12, 12, 960)]
    [InlineData(3, 3, 240)]
    public void ExtraBusesCostHalf(int buses, int rush, int cost)
    {
        var (t, line) = LongLine(buses, rush, 0);
        Assert.Equal((cost, cost, rush), (line.Upkeep, t.Buses.Network.Upkeep, t.Buses.Network.TotalBuses));
        Assert.Equal(new TransitDay(0, cost), t.Buses.CloseDay());
        Assert.Equal(-cost, line.BalanceYesterday);
    }

    [Fact]
    public void RushFollowsUsualUp_AndStopsAtIt()
    {
        var (t, line) = LongLine(3, 5, 0);
        void Usual(int n) => t.Buses.SetBuses(line.Id, n, t.Now);
        void Rush(int n) => t.Buses.SetRushBuses(line.Id, n, t.Now);
        Usual(8);
        Assert.Equal((8, 8), (line.Buses, line.RushBuses));
        Usual(3);
        Assert.Equal((3, 8), (line.Buses, line.RushBuses));
        Rush(1);
        Assert.Equal((3, 3), (line.Buses, line.RushBuses));
        Rush(99);
        Assert.Equal((3, 20), (line.Buses, line.RushBuses));
    }

    [Fact]
    public void SavedAndRestored_InTheRush_AllRun()
    {
        var (t, _) = LongLine(3, 12, 0);
        var saved = Assert.Single(t.Buses.Capture());
        Assert.Equal((3, 12), (saved.Vehicles, saved.Rush));
        foreach (var (minute, line, rush, running) in new[] { (480, saved, 12, 12), (720, saved, 12, 3), (480, saved with { Rush = 0 }, 3, 3) })
        {
            var copy = new Town().At(minute).Street(new(10, Y), new(130, Y), 4);
            copy.Build(BuildingKind.BusDepot, new(66, Y + 1), Grid.Index(66, Y));
            copy.Buses.Restore(line.Stops, [line], copy.Now);
            Assert.Equal((3, rush), (copy.Buses.Network.Lines[0].Buses, copy.Buses.Network.Lines[0].RushBuses));
            Assert.Equal(running, copy.Buses.BusesOut);
        }
    }

    [Fact]
    public void ALineWithoutExtraBuses_DoesNotNoticeTheRush()
    {
        var (t, line) = LongLine(3, 3, Late - 3);
        t.Run(2 * Town.Minute);
        var epoch = t.Buses.Network.Epoch;
        t.Heard.Clear();
        t.RunTo(Late + 5);
        Assert.False(t.Buses.Network.Rush);
        Assert.Equal((epoch, 3), (t.Buses.Network.Epoch, t.Buses.BusesOut));
        Assert.All(t.Heard.OfType<BusGo>(), g => Assert.Equal((-1, -1), (g.Trip.FromSide, g.Trip.ToSide)));
        Assert.Equal(t.Buses.HeadwayMinutes(line, false), t.Buses.HeadwayMinutes(line, true));
    }

    // ---- coming and going ----

    [Fact]
    public void ExtraBusesComeForTheRush_AndGoAfterIt()
    {
        var (t, line) = LongLine(3, 12, Morning - 20);
        foreach (var (begin, end) in new[] { (Morning, Late), (Afternoon, Evening) })
        {
            t.RunTo(begin - 1);
            Assert.Equal(3, t.Buses.BusesOut);
            for (var n = 4; n <= 12; n++)
            {
                t.Run(Town.Minute);
                Assert.Equal(n, t.Buses.BusesOut);
            }
            t.RunTo(end - 1);
            Assert.Equal(12, t.Buses.BusesOut);
            t.Run((1 + RoundMinutes(t, line) * 3 / 2) * Town.Minute);
            Assert.Equal(3, t.Buses.BusesOut);
        }
    }

    [Fact]
    public void WhoeverIsAboardIsTakenToTheirStop()
    {
        var (t, line) = LongLine(3, 12, Morning - 1);
        t.RunTo(Late - 12);
        for (var i = 0; i < 9; i++)
        {
            Wait(t, Stops[i], Stops[9]);
            Wait(t, Stops[9 - i], Stops[0]);
        }
        t.RunTo(Late - 1);
        var riders = new List<RiderAt>();
        t.Transit.Riders(riders);
        var aboard = riders.Where(r => r.Vehicle >= 0).ToDictionary(r => r.Token, r => r.Vehicle);
        t.Run(Town.Minute);
        // from here on only the three that stay may take anybody on
        Wait(t, Stops[2], Stops[8]);
        Wait(t, Stops[7], Stops[1]);
        Assert.True(aboard.Values.Distinct().Count() > 3, $"{aboard.Count} aboard");
        var taking = new HashSet<int>();
        for (var i = 0; i < 100 * Town.Minute; i++)
        {
            t.Step();
            t.Transit.Riders(riders);
            foreach (var r in riders.Where(r => r.Vehicle >= 0))
                if (aboard.TryGetValue(r.Token, out var on)) Assert.Equal(on, r.Vehicle);
                else taking.Add(r.Vehicle);
        }
        Assert.InRange(taking.Count, 1, 3);
        Assert.All(aboard.Keys, a => Assert.IsType<RideArrived>(t.End(a)));
        Assert.Equal(3, t.Buses.BusesOut);
        t.EverybodyIsAccountedFor();
        Assert.False(line.Broken);
    }

    [Fact]
    public void WhoeverWaits_GetsOnAUsualBus_OrGivesUpAsEver()
    {
        var (t, _) = LongLine(3, 12, Morning - 1);
        t.RunTo(Late - 1);
        foreach (var s in Stops[1..^1])
        {
            Wait(t, s, Stops[0]);
            Wait(t, s, Stops[9]);
        }
        t.Run(100 * Town.Minute);
        t.EverybodyIsAccountedFor();
        Assert.Contains(t.Ends, e => e is RideArrived);
        Assert.Equal(t.Buses.RidersGaveUp, t.Ends.Count(e => e is Stranded));
    }

    [Fact]
    public void ThoseThatStay_AreSpreadOut()
    {
        // twelve places in a round, some of them bunched up
        List<double> running = [0, 5, 80, 160, 170, 240, 330, 400, 480, 560, 640, 650];
        const double round = 720;
        while (running.Count > 3) running.RemoveAt(WidestGap.Spare(running, round));
        Assert.InRange(Gaps(running, round).Max(), round / 3, round * 0.6);
        Assert.Equal(0, WidestGap.Spare([100, 100, 300], 400));
        Assert.Equal(0, WidestGap.Spare([50], 400));

        var (t, line) = LongLine(3, 12, Morning - 1);
        t.RunTo(Late - 1);
        t.Heard.Clear();
        t.RunTo(Late + 2 * RoundMinutes(t, line));
        // three buses in the round come by the first stop at these times
        var at = new List<double>();
        while (at.Count < 7)
        {
            var seen = t.Heard.Count;
            t.Step();
            at.AddRange(t.Heard.Skip(seen).OfType<BusGo>().Where(g => g.Trip.From == Grid.Index(Stops[0])).Select(_ => t.Now));
        }
        var gaps = at.Zip(at.Skip(1), (a, b) => b - a).ToList();
        Assert.True(gaps.Max() <= gaps.Take(3).Sum() * 0.6, string.Join(' ', gaps.Select(g => g.ToString("0"))));

        static IEnumerable<double> Gaps(List<double> at, double round)
        {
            var order = at.Order().ToList();
            return order.Select((x, i) => i + 1 < order.Count ? order[i + 1] - x : order[0] + round - x);
        }
    }

    [Fact]
    public void ChangedInTheMiddleOfTheRush_TakesEffectAtOnce()
    {
        var (t, line) = LongLine(3, 12, Morning - 1);
        t.RunTo(Morning + 60);
        IEnumerable<int> Sent() => t.Heard.OfType<BusGo>().Select(g => g.Trip.Owner.Id).Distinct();
        t.Buses.SetRushBuses(line.Id, 5, t.Now);
        // nobody boards any but five of them
        foreach (var s in Stops) if (s != Stops[9]) Wait(t, s, Stops[9]);
        var taking = new HashSet<int>();
        var riders = new List<RiderAt>();
        for (var i = 0; i < 5 * Town.Minute; i++)
        {
            t.Step();
            t.Transit.Riders(riders);
            taking.UnionWith(riders.Where(r => r.Vehicle >= 0).Select(r => r.Vehicle));
        }
        Assert.InRange(taking.Count, 1, 5);

        t.Buses.SetRushBuses(line.Id, 12, t.Now);
        t.Run(20 * Town.Minute);
        Assert.Equal(12, t.Buses.BusesOut);

        // wanted again before they are all home: those stay, and new ones only make up for the rest
        var (known, heard) = (Sent().ToHashSet(), t.Heard.Count);
        t.Buses.SetRushBuses(line.Id, 5, t.Now);
        t.Run(Town.Minute / 2);
        var home = t.Heard.Skip(heard).OfType<BusGo>().Count(g => g.Trip.ToSide >= 0);
        Assert.InRange(home, 1, 6);
        t.Buses.SetRushBuses(line.Id, 12, t.Now);
        t.Run(15 * Town.Minute);
        Assert.Equal(12, t.Buses.BusesOut);
        Assert.Equal(home, Sent().Count(id => !known.Contains(id)));
        t.Run(60 * Town.Minute);
        t.EverybodyIsAccountedFor();
    }

    [Fact]
    public void DraggedDownAndUpAgain_NoBusIsExchanged()
    {
        var (t, line) = LongLine(3, 12, Morning - 1);
        t.RunTo(Morning + 60);
        t.Heard.Clear();
        for (var n = 11; n >= 4; n--) t.Buses.SetRushBuses(line.Id, n, t.Now);
        for (var n = 5; n <= 12; n++) t.Buses.SetRushBuses(line.Id, n, t.Now);
        t.Run(20 * Town.Minute);
        Assert.Equal(12, t.Buses.BusesOut);
        Assert.All(t.Heard.OfType<BusGo>(), g => Assert.Equal((-1, -1), (g.Trip.FromSide, g.Trip.ToSide)));
    }

    [Theory]
    [InlineData("line")]
    [InlineData("stop")]
    [InlineData("road")]
    [InlineData("depot")]
    public void RoadsGone_WhileBusesEnd_LosesNobody(string what)
    {
        var t = new Town().At(Morning - 1).Street(new(10, Y), new(130, Y), 4);
        var depot = t.Build(BuildingKind.BusDepot, new(66, Y + 1), Grid.Index(66, Y));
        var line = t.BusLine(false, Stops);
        t.Buses.SetRushBuses(line.Id, 12, t.Now);
        t.RunTo(Late - 8);
        for (var i = 0; i < 9; i++)
        {
            Wait(t, Stops[i], Stops[9]);
            Wait(t, Stops[9 - i], Stops[0]);
        }
        t.RunTo(Late + 1);
        Assert.InRange(t.Buses.BusesOut, 4, 12);
        switch (what)
        {
            case "line": t.Buses.DeleteLine(line.Id); break;
            case "stop": t.Buses.RemoveStop(Grid.Index(Stops[9]), t.Now); break;
            case "road":
                t.Roads.Set(Grid.Index(100, Y), 0);
                t.Buses.RoadsChanged(t.Now);
                break;
            case "depot": t.Demolish(depot); break;
        }
        t.Run(150 * Town.Minute);
        t.EverybodyIsAccountedFor();
        Assert.InRange(t.Buses.BusesOut, 0, 3);
    }

    [Fact]
    public void CoachesDoTheSame()
    {
        var (t, line) = Coaches(3, 12, Morning - 60);
        t.RunTo(Morning - 1);
        Assert.Equal(3, t.Buses.BusesOut);
        t.Run(Town.Minute);
        Assert.Equal(12, t.Buses.BusesOut);
        Assert.Equal(3 * 80 + 9 * 40, line.Upkeep);
        t.RunTo(Late - 10);
        var outside = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            for (var n = 0; n < 5; n++) outside.Add(Out());
            t.Run(Town.Minute * 3 / 2);
        }
        t.RunTo(Late);
        // who comes after the rush need not wait longer than for one of the usual coaches
        var headway = t.Buses.HeadwayMinutes(line, false) * Town.Minute * SimClock.PhysicsPerTick;
        var leaves = new List<double> { t.Now };
        for (var i = 0; i < 3 * RoundMinutes(t, line) * Town.Minute; i++)
        {
            var seen = t.Heard.Count;
            t.Step();
            if (t.Heard.Skip(seen).OfType<BusGo>().Any(g => g.Trip.ToOutside)) leaves.Add(t.Now);
        }
        Assert.True(leaves.Count > 5);
        Assert.InRange(leaves[1] - leaves[0], 0, headway + 10);
        Assert.Equal(3, t.Buses.BusesOut);
        Assert.All(outside, o => Assert.IsType<RideArrived>(t.End(o)));
        t.EverybodyIsAccountedFor();
        t.RunTo(Afternoon + 1);
        Assert.Equal(12, t.Buses.BusesOut);

        int Out() => t.Board(new(51, Y), new(0, Y), RidePlan.ByBus(Grid.Index(50, Y), Grid.Index(0, Y)));
    }

    [Fact]
    public void AtTheStartOfTheRush_CoachesLeaveCloseTogetherAtOnce()
    {
        foreach (var early in new[] { 60, 63, 66, 69, 72 })
        {
            var (t, line) = Coaches(3, 12, Morning - early);
            t.RunTo(Morning);
            var gap = t.Buses.HeadwayMinutes(line, true) * Town.Minute * SimClock.PhysicsPerTick;
            var leaves = new List<double> { t.Now };
            while (leaves.Count < 8)
            {
                var seen = t.Heard.Count;
                t.Step();
                if (t.Heard.Skip(seen).OfType<BusGo>().Any(g => g.Trip.ToOutside)) leaves.Add(t.Now);
            }
            Assert.All(leaves.Zip(leaves.Skip(1), (a, b) => b - a), g => Assert.InRange(g, 0, gap + 10));
        }
    }

    [Fact]
    public void WantedAgainWhileItStandsAtAStop_ItTakesOnWhoWaitsThere()
    {
        var (t, line) = LongLine(1, 2, Morning - 1);
        t.RunTo(Morning + 40);
        // the one to go, with somebody aboard who gets off where somebody else waits
        for (var i = 0; i < 6; i++) Wait(t, Stops[i], Stops[i + 1]);
        var riders = new List<RiderAt>();
        Assert.True(t.RunUntil(() => { t.Transit.Riders(riders); return riders.Exists(r => r.Vehicle >= 0); }, 40 * Town.Minute));
        t.Buses.SetRushBuses(line.Id, 1, t.Now);
        t.Run(1);
        t.Buses.SetRushBuses(line.Id, 2, t.Now);
        t.Run(80 * Town.Minute);
        Assert.Equal(2, t.Buses.BusesOut);
        t.EverybodyIsAccountedFor();
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("demolish")]
    [InlineData("gate")]
    [InlineData("back")]
    public void WhateverHappensWhileCoachesEnd_EverybodysTripEndsOnce(string what)
    {
        var (t, line) = Coaches(3, 12, Morning - 30);
        Int2 inside = new(51, Y), outside = new(0, Y);
        void Both()
        {
            var way = t.Transit.Quote(RidePlan.OffMap, Grid.Index(inside)).ByBus;
            t.Board(inside, outside, RidePlan.ByBus(way.BusIn2, way.BusIn1));
            t.Board(outside, inside, way);
        }
        t.RunTo(Late - 15);
        for (var i = 0; i < 15; i++)
        {
            Both();
            t.Run(Town.Minute);
        }
        t.Run(Town.Minute);
        Assert.InRange(t.Buses.BusesOut, 4, 12);
        Assert.True(t.Buses.TripsInProgress > 0);
        switch (what)
        {
            case "demolish": t.Demolish(line.Terminal); break;
            case "gate":
                t.Gates.Clear();
                t.Roads.Set(Grid.Index(outside), 0);
                t.Buses.RoadsChanged(t.Now);
                break;
            case "back": t.Buses.SetBuses(line.Id, 12, t.Now); break;
        }
        t.Run(150 * Town.Minute);
        t.EverybodyIsAccountedFor();
        Assert.Equal(what switch { "nothing" => 3, "back" => 12, _ => 0 }, t.Buses.BusesOut);
        if (what is "nothing" or "back") Assert.All(t.Ends, e => Assert.IsType<RideArrived>(e));
    }

    // ---- what people reckon with ----

    [Fact]
    public void AtNight_TheWayToWorkIsReckonedAsInTheRush()
    {
        // a bus line that leads to the metro, too
        static (Town, BusLine) City(int buses, int rush)
        {
            var (t, line) = LongLine(buses, rush, 120);
            t.Line(false, t.Stations(new(120, Y + 1), new(120, 60)));
            return (t, line);
        }
        var (t, _) = City(3, 12);
        var (many, few) = (City(12, 12).Item1, City(3, 3).Item1);
        Int2 home = new(13, Y);
        foreach (var work in new Int2[] { new(119, Y), new(120, 62) })
        {
            TransitQuote Ask(Town of, bool atRush) => of.Transit.Quote(Grid.Index(home), Grid.Index(work), atRush);
            Assert.True(float.IsFinite(Math.Min(Ask(t, true).Bus, Ask(t, true).Both)));
            Assert.Equal(Ask(many, false), Ask(t, true));
            Assert.Equal(Ask(few, false), Ask(t, false));
            Assert.NotEqual(Ask(t, true), Ask(t, false));
        }
        List<RideEnd> Ends(Town of, bool atRush)
        {
            var ends = new List<RideEnd>();
            of.Transit.RidesFrom(Grid.Index(home), ends, atRush);
            return ends;
        }
        Assert.Equal(Ends(many, false), Ends(t, true));
        Assert.Equal(Ends(few, false), Ends(t, false));
        // and by day it is what runs
        t.Buses.SetTime(480, t.Now);
        Assert.Equal(Ends(t, true), Ends(t, false));
        // those who only look on find the same, and leave no trace
        List<RideEnd>? aside = null;
        t.Buses.SetTime(720, t.Now);
        t.Buses.Aside(() => aside = Ends(t, true));
        Assert.Equal(Ends(t, true).Select(e => e.Cell), aside!.Select(e => e.Cell));
    }

    [Fact]
    public void LegsMatchTheQuote()
    {
        // a short way with one bus that never gets company, and a longer one with many in the rush
        var t = new Town().At(720).Street(new(10, Y), new(60, Y), 4).Street(new(10, Y), new(10, Y + 6), 4).Street(new(10, Y + 6), new(60, Y + 6), 4).Street(new(60, Y), new(60, Y + 6), 4);
        t.Build(BuildingKind.BusDepot, new(30, Y + 1), Grid.Index(30, Y));
        Int2 a = new(12, Y), b = new(58, Y);
        var direct = t.BusLine(false, a, b);
        var around = t.BusLine(false, a, new(30, Y + 6), b);
        t.Buses.SetBuses(direct.Id, 1, t.Now);
        t.Buses.SetRushBuses(direct.Id, 1, t.Now);
        t.Buses.SetBuses(around.Id, 1, t.Now);
        t.Buses.SetRushBuses(around.Id, 20, t.Now);
        foreach (var (atRush, line) in new[] { (false, direct), (true, around) })
        {
            var legs = new List<RideLeg>();
            var quote = t.Transit.Quote(Grid.Index(a), Grid.Index(b), atRush);
            t.Transit.Legs(Grid.Index(a), Grid.Index(b), quote.ByBus, legs, atRush);
            Assert.Equal(line.Id, Assert.Single(legs, l => l.Mode == ShopMode.Bus).Line);
        }
    }
}
