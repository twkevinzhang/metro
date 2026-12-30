namespace OpenCity.Sim;

/// <summary>Buses as the player and the streets see them; the lines run in <see cref="BusService"/>.</summary>
public sealed partial class SimWorld
{
    private readonly List<StandingBus> _standing = [];
    private readonly Dictionary<int, System.Numerics.Vector3> _busAt = [];

    public int BusesOut => Transit.Buses.BusesOut;
    public int BusRidersWaiting => Transit.Buses.RidersWaiting;
    public int MaxBusLoad => Transit.Buses.MaxLoad;
    /// <inheritdoc cref="BusService.TripsInProgress"/>
    public int BusTripsInProgress => Transit.Buses.TripsInProgress;
    /// <inheritdoc cref="BusService.RidersGaveUp"/>
    public int BusRidersGaveUp => Transit.Buses.RidersGaveUp;

    // ---- player actions ----

    /// <summary>Lines whose buses drive over this cell.</summary>
    public List<int> BusLinesThrough(Int2 cell) => Transit.Buses.LinesThrough(Grid.Index(cell));

    /// <summary>Place a stop on a road cell, or remove the one already there.</summary>
    public bool ToggleBusStop(Int2 cell)
    {
        if (!Roads.IsRoad(cell))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        var i = Grid.Index(cell);
        if (Buses.Stops.ContainsKey(i))
        {
            if (WhyBusStopStays(cell) != Obstacle.None)
            {
                Emit(SimEvent.Invalid);
                return false;
            }
            Transit.Buses.RemoveStop(i, Clock.PhysicsSeconds);
            return true;
        }
        if (WhyNoBusStop(cell) != Obstacle.None)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(BusNetwork.StopCost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        Transit.Buses.AddStop(i, Clock.PhysicsSeconds);
        ForgetCrosswalks();
        Emit(SimEvent.Built);
        return true;
    }

    /// <inheritdoc cref="BusService.AddLine"/>
    public bool CreateBusLine(IReadOnlyList<Int2> stops, bool loop)
    {
        var made = stops.All(Grid.InBounds) && Transit.Buses.AddLine(stops.Select(Grid.Index).ToList(), loop, Clock.PhysicsSeconds);
        Emit(made ? SimEvent.Built : SimEvent.Invalid);
        return made;
    }

    /// <inheritdoc cref="BusService.SetBuses"/>
    public bool SetLineBuses(int lineId, int count) => Transit.Buses.SetBuses(lineId, count, Clock.PhysicsSeconds);

    /// <inheritdoc cref="BusService.SetRushBuses"/>
    public bool SetLineRushBuses(int lineId, int count) => Transit.Buses.SetRushBuses(lineId, count, Clock.PhysicsSeconds);

    public bool DeleteBusLine(int lineId) => Transit.Buses.DeleteLine(lineId);

    /// <summary>Reserve (or free) the outermost lane for buses along a stretch of road.</summary>
    public bool PaintBusLane(Int2 a, Int2 b, bool on)
    {
        long cost = 0;
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (Roads.Lanes[i] > 0 && !Roads.Walkway[i] && Roads.BusLane[i] != on && on && !Roads.Highway[i] && !Roads.IsRing(i)) cost += BusNetwork.LaneCostPerCell;
        }
        if (!Budget.TrySpend(cost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        var changed = false;
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (Roads.Lanes[i] == 0 || Roads.Walkway[i] || Roads.BusLane[i] == on || Roads.Highway[i] || Roads.IsRing(i)) continue;
            Roads.BusLane[i] = on;
            changed = true;
        }
        if (changed)
        {
            Roads.Touch();
            Transit.Buses.BusLanesChanged();
        }
        return changed;
    }

    /// <inheritdoc cref="BusService.HeadwayMinutes"/>
    public float BusHeadwayMinutes(BusLine line, bool atRush = false) => Transit.Buses.HeadwayMinutes(line, atRush);

    /// <summary>Road cells a line's buses drive, stop to stop (for drawing).</summary>
    public void BusRoutePath(BusLine line, List<int> cells) => Transit.Buses.RoutePath(line, cells);

    /// <summary>The same for a line that is still being drawn.</summary>
    public List<int> BusRouteThrough(IReadOnlyList<Int2> stops, bool loop) => Transit.Buses.RouteThrough([.. stops.Select(Grid.Index)], loop);

    // ---- on the road ----

    /// <summary>All vehicles for drawing: moving traffic (buses tagged with their line colour) plus buses standing at stops.</summary>
    public void SnapshotVehicles(List<VehicleView> output)
    {
        Traffic.Snapshot(output);
        _busAt.Clear();
        var inside = output.Count;
        Traffic.SnapshotOutside(output, Clock.PhysicsSeconds);
        for (var i = 0; i < output.Count; i++)
        {
            var v = output[i];
            if (v.Kind != KindBus) continue;
            var bus = TripOwner.Of(v.Tag);
            if (bus.Purpose == TripPurpose.Bus && i < inside) _busAt[bus.Id] = new(v.X, v.Y, v.Z);
            v.Tag = bus.Purpose == TripPurpose.Bus ? Transit.Buses.ColorOf(bus.Id) : 0;
            output[i] = v;
        }
        Transit.Buses.Standing(_standing);
        foreach (var bus in _standing)
        {
            // seen on the road already, unless time has just leapt
            if (Traffic.Stands(new TripOwner(TripPurpose.Bus, bus.Id).Number)) continue;
            var v = Traffic.ViewAt(bus.Link, 0, KindBus, bus.Color, bus.Id);
            _busAt[bus.Id] = new(v.X, v.Y, v.Z);
            output.Add(v);
        }
    }

    /// <summary>Where a bus was when <see cref="SnapshotVehicles"/> last looked, or null when it was not on the road.</summary>
    internal System.Numerics.Vector3? WhereIsBus(int id) => _busAt.TryGetValue(id, out var at) ? at : null;

    private void OnBusArrive(int id, bool failed) => Transit.Buses.Arrived(id, failed, Clock.PhysicsSeconds);

    private void BusesAfterRoadsChanged() => Transit.Buses.RoadsChanged(Clock.PhysicsSeconds);

    private void StepBuses() => Transit.Buses.Step(Clock.PhysicsSeconds);

    private void BusMinute(int minute) => Transit.Buses.Minute(minute, Clock.PhysicsSeconds);

    private void BusDaily(ref long income, ref long expense)
    {
        var day = Transit.Buses.CloseDay();
        income += day.Income;
        expense += day.Expense;
    }
}
