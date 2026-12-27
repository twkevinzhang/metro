using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

/// <summary>A street along row 40 with an elevated road above its middle, and ramps up and down at both ends.</summary>
public class DeckTests
{
    private const int Y = 40, West = 10, East = 70, From = 25, To = 55;
    private static int Up(int x, int y = Y) => RoadNetwork.Deck(At(x, y));

    /// <param name="cross">Streets across below the deck, each with lights.</param>
    /// <param name="middle">The deck begins and ends where the ramps do, which then lead up the middle; else it lies over them too.</param>
    private static Streets Boulevard(bool deck = true, int cross = 0, byte lanes = 4, byte street = 4, bool middle = false)
    {
        var s = new Streets();
        s.Lay(West, Y, East, Y, street);
        for (var k = 0; k < cross; k++) s.Lay(From + 6 + k * 5, Y - 8, From + 6 + k * 5, Y + 8, 2);
        if (!deck) return s;
        for (var x = From; x <= To; x++) s.Roads.Set(Up(x), lanes);
        int west = middle ? From - 3 : From, east = middle ? To : To - 3;
        s.Roads.AddRamp(new Ramp(new(west, Y), Dir4.E, Down: false, Side: true));
        s.Roads.AddRamp(new Ramp(new(east, Y), Dir4.E, Down: true, Side: true));
        s.Roads.AddRamp(new Ramp(new(east + 3, Y), Dir4.W, Down: false, Side: true));
        s.Roads.AddRamp(new Ramp(new(west + 3, Y), Dir4.W, Down: true, Side: true));
        return s.Changed();
    }

    [Theory]
    [InlineData(false, false, 4, 4, false), InlineData(true, false, 4, 4, false), InlineData(false, true, 4, 4, false)]
    [InlineData(false, false, 2, 2, false), InlineData(false, true, 2, 4, false), InlineData(false, false, 6, 4, false)]
    [InlineData(false, false, 4, 4, true), InlineData(false, true, 2, 2, true)]
    [InlineData(false, false, 4, 6, false), InlineData(false, false, 2, 6, true)]
    public void EveryWayIsOpen(bool signals, bool leap, byte street, byte deck, bool middle)
    {
        var s = Boulevard(cross: 3, lanes: deck, street: street, middle: middle);
        s.Traffic.FixedSignals = signals;
        if (leap) s.Traffic.BeginLeap(s.Now);
        int[] ends = [At(West, Y), At(East, Y), At(From + 6, Y - 8), At(From + 11, Y + 8)];
        var id = 0;
        for (var round = 0; round < 3; round++)
            foreach (var from in ends)
            foreach (var to in ends)
                if (from != to) s.Go(from, to, id++, id % 5 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    /// <summary>Both levels full of traffic at once: those above and those below pass each other, and where lanes part and meet nobody drives into anybody.</summary>
    [Theory]
    [InlineData(4, 4, false), InlineData(2, 4, false), InlineData(2, 2, false), InlineData(4, 2, false), InlineData(6, 4, false)]
    [InlineData(4, 4, true), InlineData(2, 4, true), InlineData(2, 2, true), InlineData(6, 2, true)]
    [InlineData(2, 6, false), InlineData(4, 6, false), InlineData(6, 6, false), InlineData(4, 6, true)]
    public void BothLevelsAreUsedAtOnce(byte street, byte deck, bool middle)
    {
        var s = Boulevard(cross: 4, lanes: deck, street: street, middle: middle);
        int id = 0, stacked = 0, climbing = 0;
        // a bus that has arrived would stand there for ever
        void Clear() => s.Traffic.Recall(s.Results.Select(r => r.Owner).ToHashSet());
        for (var i = 0; i < 2400; i++)
        {
            if (i % 10 == 0) s.Go(At(West, Y), At(East, Y), id++, id % 6 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
            if (i % 10 == 5) s.Go(At(East, Y), At(West, Y), id++, id % 6 == 0 ? VehicleKinds.Bus : VehicleKinds.Car);
            if (i % 20 == 0) s.Go(At(West, Y), At(From + 11, Y + 8), id++);
            if (i % 20 == 10) s.Go(At(From + 6, Y - 8), At(From + 21, Y + 8), id++);
            s.Run(1);
            Clear();
            // not in step with those who set out
            if (i % 7 != 0) continue;
            var views = new List<VehicleView>();
            s.Traffic.Snapshot(views);
            var up = views.Where(v => v.Y == Interchange.DeckHeight).ToList();
            climbing += views.Count(v => v.Y is > 0.5f and < Interchange.DeckHeight - 0.5f && v.Pitch != 0);
            // those on a wide deck keep to its outer lanes, further out than the lanes below
            var aside = deck == 6 ? 8 : 1.5f;
            stacked += up.Count(a => views.Exists(b => b.Y == 0 && Math.Abs(a.X - b.X) < 4 && Math.Abs(a.Z - b.Z) < aside));
        }
        Assert.True(climbing > 10, $"climbing {climbing}");
        Assert.True(stacked > 5, $"stacked {stacked}");
        s.RunUntil(() =>
        {
            Clear();
            return s.Results.Count == id;
        });
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    /// <summary>The street ends below the ramps, which hang over open ground from there; those who come to its end by the street turn back.</summary>
    [Theory]
    [InlineData(2, 2), InlineData(4, 4), InlineData(6, 4), InlineData(4, 6)]
    public void RampsThatHang_AreDrivenBothWays_AndTheStreetBelowToItsEnd(byte street, byte deck)
    {
        var s = new Streets();
        s.Lay(West, Y, 31, Y, street);
        s.Lay(40, Y, East, Y, street);
        for (var x = 33; x <= 38; x++) s.Roads.Set(Up(x), deck);
        foreach (var r in new Ramp[] { new(new(30, Y), Dir4.E, false, true), new(new(33, Y), Dir4.W, true, true), new(new(38, Y), Dir4.E, true, true), new(new(41, Y), Dir4.W, false, true) }) s.Roads.AddRamp(r);
        s.Changed();
        var id = 0;
        for (var i = 0; i < 300; i++)
        {
            if (i % 5 == 0) s.Go(At(West, Y), At(East, Y), id++, id % 6 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
            if (i % 5 == 2) s.Go(At(East, Y), At(West, Y), id++);
            if (i % 40 == 0) s.Go(At(West, Y), At(31, Y), id++);
            if (i % 40 == 20) s.Go(At(31, Y), At(West, Y), id++);
            s.Run(1);
        }
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    /// <summary>What it is for: past the lights below.</summary>
    [Fact]
    public void AcrossTown_TheDeckIsQuicker()
    {
        float Seconds(bool deck)
        {
            var s = Boulevard(deck, cross: 5);
            s.Traffic.FixedSignals = true;
            for (var i = 0; i < 5; i++)
            {
                s.Go(At(West, Y), At(East, Y), i);
                s.Run(100);
            }
            s.RunUntil(() => s.Results.Count == 5);
            return s.Results.Average(r => r.Seconds);
        }
        Assert.True(Seconds(true) < Seconds(false) * 0.85f, $"{Seconds(true)} against {Seconds(false)}");
    }

    [Fact]
    public void WhoIsOnADeckThatIsTornDown_IsLost_AndNobodyBelow()
    {
        var s = Boulevard();
        s.Go(At(West, Y), At(East, Y), 1);
        s.RunUntil(() => s.Traffic.Cars.Any(c => c.X > 40 * Grid.CellMeters));
        s.Go(At(38, Y), At(48, Y), 2);
        s.Run(20);
        foreach (var r in s.Roads.Ramps.ToArray()) s.Roads.RemoveRamp(r);
        for (var x = From; x <= To; x++) s.Roads.Set(Up(x), 0);
        s.Changed();
        s.RunUntil(() => s.Results.Count == 2);
        Assert.Equal(TripOutcome.RoadGone, s.Results.Single(r => r.Owner.Id == 1).Outcome);
        Assert.Equal(TripOutcome.Arrived, s.Results.Single(r => r.Owner.Id == 2).Outcome);
    }

    [Fact]
    public void AJourneyBegunInALeap_GoesOnFromTheDeck()
    {
        var s = Boulevard();
        var id = 0;
        for (var round = 0; round < 6; round++)
        {
            for (var k = 0; k < 4; k++)
            {
                s.Go(At(West, Y), At(East, Y), id++);
                s.Go(At(East, Y), At(West, Y), id++);
            }
            s.Run(150);
            s.Traffic.BeginLeap(s.Now);
            s.Run(60);
            s.Traffic.EndLeap();
        }
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    /// <summary>Who is seen from below, as a patrol is, is over the cell.</summary>
    [Fact]
    public void WhereSomebodyIs_IsACellOfTheMap()
    {
        var s = Boulevard();
        s.Go(At(West, Y), At(East, Y), 1);
        s.RunUntil(() => s.Traffic.Cars.Any(c => c.X > 40 * Grid.CellMeters));
        var at = new List<(int owner, int cell)>();
        s.Traffic.Locate(VehicleKinds.Car, at);
        Assert.Equal(Y, at.Single().cell / Grid.Size);
    }

    /// <summary>With a lane for each nobody has to slow down for the ramp: neither who takes it nor who drives on below.</summary>
    [Theory]
    [InlineData(4, false), InlineData(4, true), InlineData(6, false), InlineData(2, false)]
    public void WhoIsAlone_DrivesOnToTheRampAndPastIt_WithoutStopping(byte street, bool middle)
    {
        foreach (var to in new[] { At(East, Y), At(From + 6, Y + 8) })
        {
            var s = Boulevard(cross: 1, street: street, middle: middle);
            s.Go(At(West, Y), to, 1);
            float slowest = 99, end = (From + 2) * Grid.CellMeters;
            s.RunUntil(() =>
            {
                if (s.Traffic.Cars.SingleOrDefault() is { } c && c.X > (West + 4) * Grid.CellMeters && c.X < end) slowest = Math.Min(slowest, c.Forward);
                return s.Results.Count == 1;
            });
            Assert.InRange(slowest, 9, 99);
        }
    }

    /// <summary>A bus lane takes the lane that leads past the ramp: the others get by all the same.</summary>
    [Fact]
    public void ABusLaneUpToTheRamp_KeepsNobodyFromPassingIt()
    {
        var s = Boulevard(cross: 1);
        for (var x = West; x <= East; x++) s.Roads.BusLane[At(x, Y)] = true;
        s.Changed();
        for (var id = 0; id < 24; id++) s.Go(At(West, Y), id % 2 == 0 ? At(East, Y) : At(From + 6, Y + 8), id, id % 6 == 0 ? VehicleKinds.Bus : VehicleKinds.Car);
        s.RunUntil(() =>
        {
            // a bus that has arrived would stand there for ever
            s.Traffic.Recall(s.Results.Select(r => r.Owner).ToHashSet());
            return s.Results.Count == 24;
        });
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    /// <summary>Who lives beside a ramp still gets there and away.</summary>
    [Theory]
    [InlineData(4, false), InlineData(2, false), InlineData(4, true)]
    public void EveryPlaceBesideARamp_IsReachedAndLeft(byte street, bool middle)
    {
        var s = Boulevard(cross: 1, street: street, middle: middle);
        var id = 0;
        for (var x = From - 3; x <= From + 3; x++)
        {
            s.Go(At(West, Y), At(x, Y), id++);
            s.Go(At(East, Y), At(x, Y), id++);
            s.Go(At(x, Y), At(East, Y), id++);
            s.Go(At(x, Y), At(West, Y), id++);
        }
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }
}
