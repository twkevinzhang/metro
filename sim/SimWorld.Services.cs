namespace OpenCity.Sim;

/// <summary>Sewage coverage effects and garbage trucks that drive real routes on the road network.</summary>
public sealed partial class SimWorld
{
    /// <summary>Vehicle owners at or below this value are garbage trucks (owner = base - truck id).</summary>
    internal const int GarbageOwnerBase = -1000;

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
    private readonly HashSet<int> _garbageTargeted = [];
    private int _nextTruckId;

    public int GarbageTrucksOut => _trucks.Count;

    internal static float ServicePenalty(Building b) =>
        (b.Sewered ? 0 : Specs.NoSewerPenalty) + (b.TrashPile ? Specs.TrashPenalty : 0);

    private void DailyGarbage(Building b)
    {
        if (b.Occupants <= 0) return;
        b.Garbage = Math.Min(b.Garbage + b.Occupants, b.Occupants * 5);
        var trash = Clock.Day - b.LastCollectedDay >= Specs.TrashDays;
        if (trash != b.TrashPile)
        {
            b.TrashPile = trash;
            CityVersion++;
        }
    }

    private void DispatchGarbageTrucks()
    {
        foreach (var dump in Buildings)
        {
            if (dump is not { Kind: BuildingKind.GarbageDump } || dump.AccessCell < 0) continue;
            var out_ = 0;
            foreach (var t in _trucks.Values) if (t.Dump == dump.Id) out_++;
            var committed = dump.CollectedToday + out_ * Specs.TruckCapacity;
            while (out_ < Specs.DumpTrucks && committed < Specs.DumpDailyCapacity)
            {
                var target = NearestGarbage(dump.Cell, ComponentOf(dump.AccessCell), int.MaxValue);
                if (target < 0) break;
                var t = new GarbageTruck { Id = _nextTruckId++, Dump = dump.Id, Target = target };
                _trucks[t.Id] = t;
                _garbageTargeted.Add(target);
                out_++;
                committed += Specs.TruckCapacity;
                Traffic.Spawn(dump.AccessCell, Buildings[target]!.AccessCell, GarbageOwnerBase - t.Id, KindGarbage, Clock.PhysicsSeconds);
            }
        }
    }

    /// <summary>Nearest building with a pile worth a stop, or bags already on the curb, that no other truck is heading to.</summary>
    private int NearestGarbage(Int2 from, int component, int maxDist)
    {
        var best = -1;
        var bestD = maxDist;
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned } || b.Garbage < 10 && !b.TrashPile || b.AccessCell < 0) continue;
            if (_garbageTargeted.Contains(b.Id) || ComponentOf(b.AccessCell) != component) continue;
            var d = b.Cell.ManhattanTo(from);
            if (d < bestD) { bestD = d; best = b.Id; }
        }
        return best;
    }

    private void OnGarbageTruckArrive(int id, bool failed)
    {
        if (!_trucks.TryGetValue(id, out var t)) return;
        if (t.Target >= 0) _garbageTargeted.Remove(t.Target);
        if (failed || Buildings.ElementAtOrDefault(t.Dump) is not { Kind: BuildingKind.GarbageDump } dump)
        {
            _trucks.Remove(id);
            return;
        }
        if (t.Returning)
        {
            dump.CollectedToday += t.Load;
            _trucks.Remove(id);
            return;
        }

        var from = dump.AccessCell;
        if (Buildings.ElementAtOrDefault(t.Target) is { Kind: BuildingKind.Zoned } stop)
        {
            var take = Math.Min(stop.Garbage, Specs.TruckCapacity - t.Load);
            stop.Garbage -= take;
            t.Load += take;
            t.Stops++;
            if (stop.Garbage < Math.Max(1, stop.Occupants))
            {
                stop.LastCollectedDay = Clock.Day;
                if (stop.TrashPile)
                {
                    stop.TrashPile = false;
                    CityVersion++;
                }
            }
            from = stop.AccessCell;
        }

        t.Target = -1;
        if (t.Load < Specs.TruckCapacity * 0.9f && t.Stops < 12 && from >= 0)
        {
            var next = NearestGarbage(Grid.FromIndex(from), ComponentOf(from), 8);
            if (next >= 0)
            {
                t.Target = next;
                _garbageTargeted.Add(next);
                Traffic.Spawn(from, Buildings[next]!.AccessCell, GarbageOwnerBase - t.Id, KindGarbage, Clock.PhysicsSeconds);
                return;
            }
        }
        t.Returning = true;
        Traffic.Spawn(from, dump.AccessCell, GarbageOwnerBase - t.Id, KindGarbage, Clock.PhysicsSeconds);
    }

    /// <summary>Trucks of a removed dump leave the road at once.</summary>
    private void RecallTrucks(int dumpId)
    {
        var gone = new HashSet<int>();
        foreach (var t in _trucks.Values)
            if (t.Dump == dumpId) gone.Add(GarbageOwnerBase - t.Id);
        if (gone.Count == 0) return;
        Traffic.RemoveOwners(gone.Contains);
        foreach (var owner in gone)
        {
            var t = _trucks[GarbageOwnerBase - owner];
            if (t.Target >= 0) _garbageTargeted.Remove(t.Target);
            _trucks.Remove(t.Id);
        }
    }
}
