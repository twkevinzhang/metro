using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

public class BusTests
{
    [Fact]
    public void ABusLane_KeepsCarsOutAndBusesIn()
    {
        var s = new Streets().Lay(10, 10, 40, 10, 4);
        for (var x = 10; x <= 40; x++) s.Roads.BusLane[At(x, 10)] = true;
        s.Changed();
        bool bus = false, car = false;
        for (var i = 0; i < 600; i++)
        {
            if (i % 5 == 0) s.Go(At(10, 10), At(40, 10), i);
            if (i % 100 == 0) s.Bus(At(10, 10), At(40, 10), i);
            s.Run(1);
            foreach (var v in s.Views())
            {
                (bus, car) = (bus || v.Kind == VehicleKinds.Bus, car || v.Kind == VehicleKinds.Car);
                Assert.Equal(v.Kind == VehicleKinds.Bus ? 5.25f : 1.75f, v.Z - 10.5f * Grid.CellMeters, 0.01f);
            }
        }
        Assert.True(bus && car);
    }

    [Fact]
    public void ABusLaneOnATwoLaneRoad_IsIgnored()
    {
        var s = new Streets().Lay(10, 10, 30, 10, 2);
        for (var x = 10; x <= 30; x++) s.Roads.BusLane[At(x, 10)] = true;
        s.Changed();
        Assert.False(s.Roads.BusLaneActive(RoadNetwork.LinkId(At(15, 10), 0)));
        s.Go(At(10, 10), At(30, 10), 1);
        s.Run(400);
        Assert.Equal(TripOutcome.Arrived, Assert.Single(s.Results).Outcome);
    }

    /// <summary>Jams do not lure buses off their lane: they go by speed limits.</summary>
    [Fact]
    public void BusesHaveTravelTimesOfTheirOwn()
    {
        var s = new Streets().Lay(10, 10, 40, 10, 4);
        var plain = s.Traffic.Buses.TravelSeconds(At(10, 10), At(40, 10));
        Assert.Equal(s.Traffic.Drives.TravelSeconds(At(10, 10), At(40, 10)), plain);
        for (var x = 10; x <= 40; x++) s.Roads.BusLane[At(x, 10)] = true;
        s.Roads.Touch();
        s.Changed();
        Assert.Equal(plain / Shared.BusLaneBoost, s.Traffic.Buses.TravelSeconds(At(10, 10), At(40, 10)), 0.01f);
        Assert.Equal(plain, s.Traffic.Drives.TravelSeconds(At(10, 10), At(40, 10)));
    }

    /// <summary>Out of its depot, past other buildings and another depot, to its stop in the street, and home again; the lots lie south of the road.</summary>
    [Fact]
    public void ABusDrivesIntoItsOwnDepotAndNowhereElse()
    {
        const int Y = 20, Depot = 25, Stop = 45, Other = 35;
        var s = new Streets().Lay(20, Y, 60, Y, 2);
        for (var x = 20; x <= 60; x++) s.Traffic.SetLot(At(x, Y + 1), LotKind.Building);
        s.Traffic.SetLot(At(Depot, Y + 1), LotKind.BusDepot);
        s.Traffic.SetLot(At(Other, Y + 1), LotKind.BusDepot);
        static bool InLot(VehicleView v) => v.Z / Grid.CellMeters >= Y + 1;

        s.Bus(At(Depot, Y), At(Stop, Y), depot: At(Depot, Y));
        s.RunUntil(() => s.Traffic.Count == 1);
        Assert.True(InLot(s.Views()[0]), "it comes out of the depot");
        s.RunUntil(() => s.Results.Count == 1);
        Assert.False(InLot(Assert.Single(s.Views())), "it stands in the street");
        Assert.True(s.Traffic.Stands(new TripOwner(TripPurpose.Bus, 0).Number));

        s.Bus(At(Stop, Y), At(Other, Y));
        s.RunUntil(() => s.Results.Count == 2);
        Assert.False(InLot(Assert.Single(s.Views())), "that is not its depot");

        s.Bus(At(Other, Y), At(Depot, Y), depot: At(Depot, Y));
        var last = s.Views()[0];
        s.RunUntil(() =>
        {
            if (s.Views() is [var v]) last = v;
            return s.Results.Count == 3;
        });
        Assert.True(InLot(last), "it goes back into the depot");
        Assert.Equal(0, s.Traffic.Count);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    /// <summary>A leap takes the bus off the road and puts it back; it must still know its depot.</summary>
    [Fact]
    public void ABusOnItsWayHome_FindsItsDepotAfterALeapToo()
    {
        const int Y = 20;
        var s = new Streets().Lay(20, Y, 60, Y, 2);
        s.Traffic.SetLot(At(25, Y + 1), LotKind.BusDepot);
        s.Bus(At(55, Y), At(25, Y), depot: At(25, Y));
        s.Run(50);
        s.Traffic.BeginLeap(s.Now);
        Assert.Equal(0, s.Traffic.Count);
        s.Run(50);
        s.Traffic.EndLeap();
        VehicleView last = default;
        s.RunUntil(() =>
        {
            if (s.Views() is [var v]) last = v;
            return s.Results.Count == 1;
        });
        Assert.True(last.Z / Grid.CellMeters >= Y + 1);
        Assert.Equal(0, s.Traffic.Count);
    }

    [Fact]
    public void WhereNoLotIsLeft_CarsStopInTheStreet()
    {
        var s = new Streets().Lay(20, 20, 60, 20, 2);
        s.Traffic.SetLot(At(50, 21), LotKind.Building);
        float Deepest(int id)
        {
            var z = 0f;
            s.Go(At(25, 20), At(50, 20), id);
            s.RunUntil(() =>
            {
                foreach (var v in s.Views()) z = Math.Max(z, v.Z / Grid.CellMeters);
                return s.Results.Count == id;
            });
            return z;
        }
        Assert.True(Deepest(1) > 21);
        s.Traffic.SetLot(At(50, 21), LotKind.None);
        Assert.True(Deepest(2) < 21);
    }

    [Fact]
    public void CarsTurnIntoTheCarPark_NotTheHouseOpposite()
    {
        const int Y = 20;
        var s = new Streets().Lay(20, Y, 60, Y, 2);
        s.Traffic.SetLot(At(50, Y + 1), LotKind.Building);
        s.Traffic.SetLot(At(50, Y - 1), LotKind.CarPark);
        // rows of the lots they were seen in, on the way to somewhere or back from there
        (float Least, float Most) Seen(int from, int to, int id, int lot)
        {
            var (least, most) = (float.MaxValue, 0f);
            s.Traffic.Send(new TripRequest(Streets.Person(id), VehicleKinds.Car, from, to, DepotCell: lot), s.Now);
            s.RunUntil(() =>
            {
                foreach (var v in s.Views()) (least, most) = (Math.Min(least, v.Z / Grid.CellMeters), Math.Max(most, v.Z / Grid.CellMeters));
                return s.Results.Count == id;
            });
            return (least, most);
        }
        int home = At(25, Y), door = At(50, Y);
        Assert.True(Seen(home, door, 1, door) is { Least: < Y, Most: < Y + 1 }, "into the car park");
        Assert.True(Seen(door, home, 2, door) is { Least: < Y, Most: < Y + 1 }, "out of it");
        Assert.True(Seen(home, door, 3, -1) is { Least: >= Y, Most: > Y + 1 }, "to the house, whoever has no space");
    }
}
