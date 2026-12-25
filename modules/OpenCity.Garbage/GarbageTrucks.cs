namespace OpenCity.Sim;

/// <summary>Garbage that piles up at buildings, and the trucks that drive real routes to bring it to the dumps.</summary>
/// <param name="states">The garbage of each building, by its number.</param>
/// <param name="send">Told of every truck that is to leave or to vanish.</param>
public sealed class GarbageTrucks(IBuildings buildings, IReadOnlyList<GarbageState?> states, RoadNetwork roads, RoadComponents components, SimClock clock, Action<GarbageOrder> send)
{
    private sealed class GarbageTruck
    {
        public int Id;
        public int Dump;
        public int Load;
        public int Target = -1;
        public bool Returning;
        public int Stops;
    }

    private readonly Dictionary<int, GarbageTruck> _trucks = [];
    private readonly HashSet<int> _targeted = [];
    private int _nextTruckId;

    public int Out => _trucks.Count;

    private Lot? Find(int id) => buildings.Exists(id) ? buildings.Lot(id) : null;

    private static TripOwner OwnerOf(GarbageTruck t) => new(TripPurpose.Garbage, t.Id);

    /// <summary>Closes a building's day, by the people in it at this moment. Returns whether its curb looks different now.</summary>
    public bool CloseDay(int id)
    {
        var occupants = buildings.Occupants(id);
        if (occupants <= 0) return false;
        var state = states[id]!;
        state.Garbage = Math.Min(state.Garbage + occupants, occupants * GarbageSpecs.BinDays);
        var trash = clock.Day - state.LastCollectedDay >= GarbageSpecs.TrashDays;
        if (trash == state.TrashPile) return false;
        state.TrashPile = trash;
        return true;
    }

    /// <summary>The dumps start the day empty.</summary>
    public void EmptyDumps()
    {
        for (var id = 0; id < buildings.Count; id++)
            if (Find(id) is { Kind: BuildingKind.GarbageDump }) states[id]!.CollectedToday = 0;
    }

    /// <summary>Every dump sends out what trucks it has left, as long as there is a pile to fetch and room for it.</summary>
    public void SendOut()
    {
        for (var id = 0; id < buildings.Count; id++)
        {
            if (Find(id) is not { Kind: BuildingKind.GarbageDump, AccessCell: >= 0 } dump) continue;
            var out_ = 0;
            foreach (var t in _trucks.Values) if (t.Dump == dump.Id) out_++;
            var committed = states[id]!.CollectedToday + out_ * GarbageSpecs.TruckCapacity;
            while (out_ < GarbageSpecs.DumpTrucks && committed < GarbageSpecs.DumpDailyCapacity)
            {
                var target = Nearest(dump.Cell, components.Of(dump.AccessCell), int.MaxValue);
                if (target < 0) break;
                var t = new GarbageTruck { Id = _nextTruckId++, Dump = dump.Id, Target = target };
                _trucks[t.Id] = t;
                _targeted.Add(target);
                out_++;
                committed += GarbageSpecs.TruckCapacity;
                Go(t, dump.AccessCell, buildings.Lot(target).AccessCell);
            }
        }
    }

    /// <summary>The truck may be there before this returns, so it has to be on the books by now.</summary>
    private void Go(GarbageTruck t, int from, int to) => send(new GarbageOrder.Go(new TripRequest(OwnerOf(t), VehicleKinds.Garbage, from, to)));

    /// <summary>Nearest building with a pile worth a stop, or bags already on the curb, that no other truck is heading to. Closed streets have to wait: a truck sent there would only be lost to the others.</summary>
    private int Nearest(Int2 from, int component, int maxDist)
    {
        var best = -1;
        var bestD = maxDist;
        for (var id = 0; id < buildings.Count; id++)
        {
            if (Find(id) is not { Kind: BuildingKind.Zoned, AccessCell: >= 0 } b) continue;
            if (states[id] is { Garbage: < GarbageSpecs.WorthAStop, TrashPile: false }) continue;
            if (_targeted.Contains(id) || roads.Closed[b.AccessCell] || components.Of(b.AccessCell) != component) continue;
            var d = b.Cell.ManhattanTo(from);
            if (d < bestD) { bestD = d; best = id; }
        }
        return best;
    }

    /// <summary>A truck is where it was sent, or failed to get there. Returns whether a curb looks different now.</summary>
    public bool Arrived(int id, bool failed)
    {
        if (!_trucks.TryGetValue(id, out var t)) return false;
        if (t.Target >= 0) _targeted.Remove(t.Target);
        if (failed || Find(t.Dump) is not { Kind: BuildingKind.GarbageDump } dump)
        {
            _trucks.Remove(id);
            return false;
        }
        if (t.Returning)
        {
            states[dump.Id]!.CollectedToday += t.Load;
            _trucks.Remove(id);
            return false;
        }

        var cleared = false;
        var from = dump.AccessCell;
        if (Find(t.Target) is { Kind: BuildingKind.Zoned } stop)
        {
            cleared = Load(t, stop.Id);
            from = stop.AccessCell;
        }

        t.Target = -1;
        if (t.Load < GarbageSpecs.TruckCapacity * GarbageSpecs.FullEnough && t.Stops < GarbageSpecs.MaxStops && from >= 0)
        {
            var next = Nearest(Grid.FromIndex(from), components.Of(from), GarbageSpecs.NextStopCells);
            if (next >= 0)
            {
                t.Target = next;
                _targeted.Add(next);
                Go(t, from, buildings.Lot(next).AccessCell);
                return cleared;
            }
        }
        t.Returning = true;
        Go(t, from, dump.AccessCell);
        return cleared;
    }

    /// <summary>Takes what still fits; returns whether that cleared bags off the curb.</summary>
    private bool Load(GarbageTruck t, int id)
    {
        var stop = states[id]!;
        var take = Math.Min(stop.Garbage, GarbageSpecs.TruckCapacity - t.Load);
        stop.Garbage -= take;
        t.Load += take;
        t.Stops++;
        if (stop.Garbage >= Math.Max(1, buildings.Occupants(id))) return false;
        stop.LastCollectedDay = clock.Day;
        var cleared = stop.TrashPile;
        stop.TrashPile = false;
        return cleared;
    }

    /// <summary>Trucks of a removed dump leave the road at once.</summary>
    public void Recall(int dumpId)
    {
        var gone = new HashSet<TripOwner>();
        foreach (var t in _trucks.Values)
            if (t.Dump == dumpId) gone.Add(OwnerOf(t));
        if (gone.Count == 0) return;
        send(new GarbageOrder.Recall(gone));
        foreach (var owner in gone)
        {
            var t = _trucks[owner.Id];
            if (t.Target >= 0) _targeted.Remove(t.Target);
            _trucks.Remove(t.Id);
        }
    }
}
