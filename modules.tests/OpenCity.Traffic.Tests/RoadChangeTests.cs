using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

/// <summary>
/// Roads change under those who are on them. Whatever somebody is doing just then, their trip ends once: never twice, and
/// never without a word.
/// </summary>
public class RoadChangeTests
{
    private const int Y = 20;

    private static Streets Road() => new Streets().Lay(20, Y, 60, Y, 2);

    /// <summary>Runs until everybody is done, and longer, and gives back how each trip ended, by its number.</summary>
    private static TripOutcome[] Ends(Streets s, int trips)
    {
        s.RunUntil(() => s.Traffic.Count + s.Traffic.PendingCount == 0);
        s.Run(300);
        Assert.Equal(Enumerable.Range(0, trips), s.Results.Select(r => r.Owner.Id).Order());
        return s.Results.OrderBy(r => r.Owner.Id).Select(r => r.Outcome).ToArray();
    }

    private static Car Only(Streets s) => Assert.Single(s.Traffic.Cars);

    /// <summary>One car, stopped at the first moment it is as asked.</summary>
    private static Streets Until(Streets s, int from, int to, Func<Car, bool> at)
    {
        s.Go(from, to, 0);
        s.RunUntil(() => s.Traffic.Cars is [var c] && at(c));
        return s;
    }

    private static Func<Car, bool> Past(int x) => c => c.X > x * Grid.CellMeters;

    // ---- driving straight on ----

    [Fact]
    public void TheRoadUnderACar_TakesTheTripWithIt()
    {
        var s = Until(Road(), At(25, Y), At(55, Y), Past(40));
        s.Lay(39, Y, 42, Y, 0);
        Assert.Equal(TripOutcome.RoadGone, Assert.Single(s.Results).Outcome);
        Assert.Equal([TripOutcome.RoadGone], Ends(s, 1));
    }

    [Fact]
    public void ACutAhead_SendsACarBackToWhereItCameFrom()
    {
        var s = Until(Road(), At(25, Y), At(55, Y), Past(40));
        s.Lay(50, Y, 50, Y, 0);
        Assert.Empty(s.Results);
        Assert.Equal((At(25, Y), true), (Only(s).Dest, Only(s).TurnedBack));
        Assert.Equal([TripOutcome.TurnedBack], Ends(s, 1));
    }

    [Fact]
    public void ACutBehind_IsNoneOfItsBusiness()
    {
        var s = Until(Road(), At(25, Y), At(55, Y), Past(40));
        s.Lay(30, Y, 30, Y, 0);
        Assert.Equal([TripOutcome.Arrived], Ends(s, 1));
    }

    [Fact]
    public void ACutOnBothSides_LeavesNowhereToGo()
    {
        var s = Until(Road(), At(25, Y), At(55, Y), Past(40));
        s.Roads.Set(At(30, Y), 0);
        s.Lay(50, Y, 50, Y, 0);
        Assert.Equal(TripOutcome.NoRoute, Assert.Single(s.Results).Outcome);
        Assert.Equal([TripOutcome.NoRoute], Ends(s, 1));
    }

    [Fact]
    public void WhereAnotherRoadLeadsThere_TheyDriveRound()
    {
        var s = Road().Lay(35, Y, 35, Y + 6, 2).Lay(35, Y + 6, 55, Y + 6, 2).Lay(55, Y, 55, Y + 6, 2);
        Until(s, At(25, Y), At(58, Y), Past(30));
        s.Lay(45, Y, 45, Y, 0);
        Assert.Equal([TripOutcome.Arrived], Ends(s, 1));
    }

    // ---- crossing a junction ----

    private static Streets AtTheCrossing()
    {
        var s = Until(Road().Lay(40, Y - 8, 40, Y + 8, 2), At(25, Y), At(55, Y), c => c.Crossing);
        Assert.Equal(At(40, Y), Only(s).Leg.Cell);
        return s;
    }

    [Fact]
    public void WhoIsCrossing_CountsAsOnTheRoadBeyond()
    {
        var s = AtTheCrossing();
        s.Lay(41, Y, 41, Y, 0);
        Assert.Equal(TripOutcome.RoadGone, Assert.Single(s.Results).Outcome);
        Assert.Equal([TripOutcome.RoadGone], Ends(s, 1));
    }

    [Fact]
    public void WhoIsCrossing_DrivesOn_WhenTheRoadBehindGoes()
    {
        var s = AtTheCrossing();
        s.Lay(38, Y, 38, Y, 0);
        Assert.Equal([TripOutcome.Arrived], Ends(s, 1));
    }

    [Fact]
    public void WhoIsCrossing_TurnsBack_WhenTheRoadIsCutFurtherOn()
    {
        var s = AtTheCrossing();
        s.Lay(50, Y, 50, Y, 0);
        Assert.Equal([TripOutcome.TurnedBack], Ends(s, 1));
    }

    [Fact]
    public void TheJunctionItself_TakesWhoIsOnItAlong()
    {
        var s = AtTheCrossing();
        s.Lay(40, Y, 40, Y, 0);
        Assert.Equal([TripOutcome.RoadGone], Ends(s, 1));
    }

    [Fact]
    public void AJunctionThatStopsBeingOne_LetsThemThrough()
    {
        var s = AtTheCrossing();
        s.Lay(40, Y - 8, 40, Y - 1, 0).Lay(40, Y + 1, 40, Y + 8, 0);
        Assert.False(s.Roads.IsIntersection(At(40, Y)));
        Assert.Equal([TripOutcome.Arrived], Ends(s, 1));
    }

    // ---- waiting to set off ----

    /// <summary>Twelve cars from the same place: some on the road, the rest still waiting for room on it.</summary>
    private static Streets Queue(out int driving)
    {
        var s = Road();
        for (var i = 0; i < 12; i++) s.Go(At(25, Y), At(55, Y), i);
        s.Run(60);
        driving = s.Traffic.Count;
        Assert.InRange(driving, 2, 10);
        Assert.Equal(12, driving + s.Traffic.PendingCount);
        return s;
    }

    [Fact]
    public void WhoHasNotSetOff_StaysAtHome_WhenTheRoadIsCut()
    {
        var s = Queue(out var driving);
        s.Lay(50, Y, 50, Y, 0);
        Assert.Equal(12 - driving, s.Results.Count);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.NoRoute, r.Outcome));
        Assert.Equal(0, s.Traffic.PendingCount);
        var ends = Ends(s, 12);
        Assert.Equal(driving, ends.Count(e => e == TripOutcome.TurnedBack));
    }

    [Fact]
    public void WhoHasNotSetOff_StaysAtHome_WhenTheRoadBeforeTheDoorGoes()
    {
        var s = Queue(out var driving);
        s.Lay(25, Y, 25, Y, 0);
        Assert.Equal(12 - driving, s.Results.Count(r => r.Outcome == TripOutcome.NoRoute));
        Assert.Equal(12, Ends(s, 12).Length);
    }

    [Fact]
    public void WhoHasNotSetOff_StillDoes_WhenTheChangeIsElsewhere()
    {
        var s = Queue(out _);
        s.Lay(21, Y, 21, Y, 0);
        Assert.All(Ends(s, 12), e => Assert.Equal(TripOutcome.Arrived, e));
    }

    // ---- turning off into a building ----

    private static Streets TurningIn() => Until(Road().Building(At(50, Y + 1)), At(25, Y), At(50, Y), c => c.Pull == Pull.In);

    [Theory]
    [InlineData(21)]
    [InlineData(58)]
    public void WhoIsTurningIn_GetsThere_WhenTheChangeIsElsewhere(int cut)
    {
        var s = TurningIn();
        s.Lay(cut, Y, cut, Y, 0);
        Assert.Equal([TripOutcome.Arrived], Ends(s, 1));
    }

    [Fact]
    public void WhoIsTurningIn_GoesWithTheRoadBeforeTheDoor()
    {
        var s = TurningIn();
        s.Lay(48, Y, 52, Y, 0);
        Assert.Equal([TripOutcome.RoadGone], Ends(s, 1));
    }

    [Fact]
    public void WhoIsTurningIn_CanStillBeRecalled_AfterAChange()
    {
        var s = TurningIn();
        s.Lay(21, Y, 21, Y, 0);
        s.Traffic.Recall(new HashSet<TripOwner> { Person(0) });
        s.Run(300);
        Assert.Equal((0, 0), (s.Traffic.Count, s.Results.Count));
    }

    // ---- standing at a stop ----

    private static readonly TripOwner Bus = new(TripPurpose.Bus, 0);

    private static Streets AtTheStop()
    {
        var s = Road();
        s.Bus(At(25, Y), At(40, Y));
        s.RunUntil(() => s.Results.Count == 1);
        Assert.True(s.Traffic.Stands(Bus.Number));
        return s;
    }

    /// <summary>Its trip is over: it goes with the road, and nobody is told of a trip twice.</summary>
    [Fact]
    public void ABusAtItsStop_HasNoTripToLose()
    {
        var s = AtTheStop();
        s.Lay(39, Y, 42, Y, 0);
        Assert.Equal(0, s.Traffic.Count);
        Assert.False(s.Traffic.Stands(Bus.Number));
        s.Run(300);
        Assert.Equal(TripOutcome.Arrived, Assert.Single(s.Results).Outcome);
    }

    [Theory]
    [InlineData(55, TripOutcome.Arrived)]
    [InlineData(25, TripOutcome.NoRoute)]
    public void ABusAtItsStop_StaysThere_AndItsNextTripEndsOnce(int next, TripOutcome end)
    {
        var s = AtTheStop();
        s.Lay(30, Y, 30, Y, 0);
        s.Run(100);
        Assert.Single(s.Results);
        Assert.True(Only(s).Standing);
        s.Bus(At(40, Y), At(next, Y));
        s.RunUntil(() => s.Results.Count > 1);
        s.Run(300);
        Assert.Equal([TripOutcome.Arrived, end], s.Results.Select(r => r.Outcome));
        Assert.Equal(end == TripOutcome.Arrived ? 1 : 0, s.Traffic.Count);
    }

    [Fact]
    public void ABusUnderWay_TurnsBack_AndStandsWhereItCameFrom()
    {
        var s = Road();
        s.Bus(At(25, Y), At(55, Y));
        s.RunUntil(() => s.Traffic.Cars is [var c] && Past(35)(c));
        s.Lay(50, Y, 50, Y, 0);
        s.RunUntil(() => s.Results.Count == 1);
        s.Run(300);
        Assert.Equal(new(Bus, TripOutcome.TurnedBack), (Assert.Single(s.Results).Owner, s.Results[0].Outcome));
        Assert.Equal(1, s.Traffic.Count);
    }

    // ---- on the way back ----

    private static Streets TurnedBack()
    {
        var s = Until(Road(), At(25, Y), At(55, Y), Past(45));
        s.Lay(52, Y, 52, Y, 0);
        s.RunUntil(() => RoadNetwork.LinkDir(SolidTraffic.LinkOf(Only(s))) == (int)Dir4.W && Only(s).X < 45 * Grid.CellMeters);
        Assert.True(Only(s).TurnedBack);
        Assert.Empty(s.Results);
        return s;
    }

    [Fact]
    public void WhoIsOnTheWayBack_IsLost_WhenThatIsCutToo()
    {
        var s = TurnedBack();
        s.Lay(30, Y, 30, Y, 0);
        Assert.Equal([TripOutcome.NoRoute], Ends(s, 1));
    }

    [Fact]
    public void WhoIsOnTheWayBack_GoesOnBack_WhenTheRoadIsMendedAgain()
    {
        var s = TurnedBack();
        s.Lay(52, Y, 52, Y, 2);
        Assert.Equal([TripOutcome.TurnedBack], Ends(s, 1));
    }

    [Fact]
    public void WhoIsOnTheWayBack_GoesWithTheRoadUnderIt()
    {
        var s = TurnedBack();
        s.Lay(42, Y, 46, Y, 0);
        Assert.Equal([TripOutcome.RoadGone], Ends(s, 1));
    }

    // ---- one-way streets and new roads ----

    [Fact]
    public void AStreetMadeOneWayAgainstThem_IsGoneForThem()
    {
        var s = Until(Road(), At(25, Y), At(55, Y), Past(40));
        for (var x = 38; x <= 43; x++) s.Roads.SetOneWay(At(x, Y), (sbyte)Dir4.W);
        s.Changed();
        Assert.Equal([TripOutcome.RoadGone], Ends(s, 1));
    }

    [Fact]
    public void AStreetMadeOneWayFurtherOn_TurnsThemBack()
    {
        var s = Until(Road(), At(25, Y), At(55, Y), Past(40)).OneWay(At(50, Y), Dir4.W);
        Assert.Equal([TripOutcome.TurnedBack], Ends(s, 1));
    }

    [Fact]
    public void AStreetMadeOneWayTheirWay_ChangesNothing()
    {
        var s = Queue(out _);
        for (var x = 20; x <= 60; x++) s.Roads.SetOneWay(At(x, Y), (sbyte)Dir4.E);
        s.Changed();
        Assert.All(Ends(s, 12), e => Assert.Equal(TripOutcome.Arrived, e));
    }

    [Fact]
    public void ANewRoadAcross_MakesAJunctionOfTheStreetTheyAreOn()
    {
        var s = Queue(out _);
        s.Lay(27, Y - 5, 27, Y + 5, 2).Lay(40, Y - 5, 40, Y + 5, 4);
        Assert.True(s.Roads.IsIntersection(At(27, Y)));
        Assert.All(Ends(s, 12), e => Assert.Equal(TripOutcome.Arrived, e));
    }

    [Fact]
    public void AWiderRoad_CarriesThemOn()
    {
        var s = Queue(out _);
        s.Lay(20, Y, 60, Y, 6);
        Assert.All(Ends(s, 12), e => Assert.Equal(TripOutcome.Arrived, e));
    }

    // ---- all at once ----

    /// <summary>
    /// A town full of cars and buses whose streets are torn up, mended, laid and turned one-way all the time, some of it while
    /// time leaps. Cars go once each; a bus is sent on from wherever its last trip was said to have ended.
    /// </summary>
    [Theory]
    [InlineData(1, false), InlineData(2, false), InlineData(3, false), InlineData(4, false), InlineData(5, false), InlineData(6, false)]
    [InlineData(1, true), InlineData(2, true), InlineData(3, true), InlineData(4, true)]
    [InlineData(1, false, true), InlineData(2, false, true), InlineData(3, false, true), InlineData(4, true, true)]
    public void InATownAlwaysUnderRepair_EveryTripEndsExactlyOnce(int seed, bool leaps, bool buildings = false)
    {
        const int O = 20, Block = 6, Blocks = 4, Size = Block * Blocks, Cars = 500, Buses = 6;
        var s = new Streets();
        for (var i = 0; i <= Blocks; i++)
        {
            var lanes = i % 2 == 0 ? (byte)4 : (byte)2;
            s.Lay(O, O + i * Block, O + Size, O + i * Block, lanes).Lay(O + i * Block, O, O + i * Block, O + Size, lanes);
        }
        var streets = Enumerable.Range(0, Grid.CellCount).Where(c => s.Roads.Lanes[c] > 0).ToArray();
        var was = streets.ToDictionary(c => c, c => s.Roads.Lanes[c]);
        if (buildings)
            for (var c = 0; c < Grid.CellCount; c++)
                if (s.Roads.Lanes[c] == 0) s.Building(c);
        var rng = new Random(seed);
        int Any()
        {
            while (true)
                if (streets[rng.Next(streets.Length)] is var c && s.Roads.Lanes[c] > 0) return c;
        }
        // trips each owner has been sent on, less those said to have ended
        var open = new Dictionary<TripOwner, int>();
        var again = new Queue<int>();
        s.Told = r =>
        {
            Assert.True(--open[r.Owner] == 0, $"{r.Owner} ended twice");
            if (r.Owner.Purpose == TripPurpose.Bus) again.Enqueue(r.Owner.Id);
        };
        var at = new int[Buses];
        void Ride(int bus)
        {
            var from = s.Roads.Lanes[at[bus]] > 0 ? at[bus] : Any();
            at[bus] = Any();
            open[new(TripPurpose.Bus, bus)] = 1;
            s.Bus(from, at[bus], bus);
        }
        for (var b = 0; b < Buses; b++)
        {
            at[b] = Any();
            Ride(b);
        }
        for (var i = 0; i < Cars; i++)
        {
            int from = Any(), to = Any();
            open[Person(i)] = 1;
            s.Go(from, to, i, i % 5 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
            s.Run(10);
            for (var n = again.Count; n > 0; n--) Ride(again.Dequeue());
            if (i % 8 == 0)
            {
                var cell = streets[rng.Next(streets.Length)];
                switch (rng.Next(4))
                {
                    case 0 or 1: s.Roads.Set(cell, 0); break;
                    case 2 when s.Roads.Lanes[cell] > 0: s.Roads.SetOneWay(cell, (sbyte)rng.Next(4)); break;
                    default: s.Roads.Set(cell, was[cell]); break;
                }
                s.Changed();
            }
            if (leaps && i % 50 == 20) s.Traffic.BeginLeap(s.Now);
            if (leaps && i % 50 == 40) s.Traffic.EndLeap();
        }
        // the town is mended, so that nobody has to wait for ever
        foreach (var c in streets)
        {
            s.Roads.Set(c, was[c]);
            s.Roads.SetOneWay(c, -1);
        }
        s.Changed();
        s.Traffic.EndLeap();
        s.RunUntil(() =>
        {
            // a bus with nowhere left to go would stand in everybody's way for ever
            if (again.Count > 0) s.Traffic.Recall(again.Select(b => new TripOwner(TripPurpose.Bus, b)).ToHashSet());
            again.Clear();
            return open.Values.All(n => n == 0);
        });
        Assert.Equal(0, s.Traffic.Count + s.Traffic.PendingCount);
        Assert.Equal(Cars, s.Results.Count(r => r.Owner.Purpose == TripPurpose.Person));
        Assert.True(s.Results.Select(r => r.Outcome).Distinct().Count() >= 4, "the town was too quiet to tell anything");
    }
}
