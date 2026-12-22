namespace OpenCity.Sim.Tests;

/// <summary>Roads and the traffic on them, without a city: whoever arrives is only written down.</summary>
internal sealed class Streets
{
    public readonly RoadNetwork Roads = new();
    public readonly RoadComponents Components;
    public readonly Traffic Traffic;
    public readonly List<TripResult> Results = [];
    /// <summary>Hears of each trip right after it was written down.</summary>
    public Action<TripResult>? Told;
    public long Tick;

    public Streets()
    {
        Components = new RoadComponents(Roads);
        Traffic = new Traffic(Roads, Components, r =>
        {
            Results.Add(r);
            Told?.Invoke(r);
        });
    }

    public double Now => Tick * SimClock.PhysicsPerTick;

    public static int At(int x, int y) => Grid.Index(x, y);

    /// <summary>Lays a road, or with 0 lanes takes it away, and tells traffic.</summary>
    public Streets Lay(int x0, int y0, int x1, int y1, byte lanes)
    {
        for (var x = x0; x <= x1; x++)
        for (var y = y0; y <= y1; y++) Roads.Set(At(x, y), lanes);
        return Changed();
    }

    /// <summary>Puts a building on a cell, for those who call at the road beside it to drive into.</summary>
    public Streets Building(int cell)
    {
        Traffic.SetLot(cell, LotKind.Building);
        return this;
    }

    public Streets OneWay(int cell, Dir4 dir)
    {
        Roads.SetOneWay(cell, (sbyte)dir);
        return Changed();
    }

    public Streets Changed()
    {
        Components.Recompute();
        Traffic.OnRoadsChanged();
        return this;
    }

    public static TripOwner Person(int id) => new(TripPurpose.Person, id);

    public void Go(int from, int to, int id, byte kind = VehicleKinds.Car) => Traffic.Send(new TripRequest(Person(id), kind, from, to), Now);

    public void Bus(int from, int to, int id = 0, int depot = -1) =>
        Traffic.Send(new TripRequest(new(TripPurpose.Bus, id), VehicleKinds.Bus, from, to, DepotCell: depot), Now);

    public void Enter(int gate, int to, int id, byte kind = VehicleKinds.Car) =>
        Traffic.Send(new TripRequest(new(TripPurpose.Party, id), kind, gate, to, FromOutside: true), Now);

    /// <summary>What the city does each tick, as far as traffic goes.</summary>
    public void Run(int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            Tick++;
            Traffic.Step(Now, (float)SimClock.PhysicsPerTick);
            Traffic.AdmitFromOutside(Tick, Now);
            if (Tick % 1500 == 0) Traffic.RefreshCongestion();
        }
    }

    public void RunUntil(Func<bool> done, int most = 20_000)
    {
        for (var i = 0; !done(); i++)
        {
            Assert.True(i < most, $"still {Traffic.Count} on the road and {Traffic.PendingCount} waiting, {Results.Count} done");
            Run(1);
        }
    }

    public List<VehicleView> Views()
    {
        var views = new List<VehicleView>();
        Traffic.Snapshot(views);
        return views;
    }
}
