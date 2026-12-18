namespace OpenCity.Sim;

public sealed partial class SimWorld
{
    private static IEnumerable<Int2> Rect(Int2 a, Int2 b)
    {
        int x0 = Math.Max(0, Math.Min(a.X, b.X)), x1 = Math.Min(Grid.Size - 1, Math.Max(a.X, b.X));
        int y0 = Math.Max(0, Math.Min(a.Y, b.Y)), y1 = Math.Min(Grid.Size - 1, Math.Max(a.Y, b.Y));
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
            yield return new Int2(x, y);
    }

    public static long RoadCost(byte lanes) => Specs.RoadCostPer2Lanes * (lanes / 2);

    /// <summary>A road cell over the river is a bridge and costs several times as much.</summary>
    public long RoadCost(int cell, byte lanes) => RoadCost(lanes) * (Water[cell] ? BridgeCostFactor : 1);

    public long QuoteRoad(Int2 a, Int2 b, byte lanes)
    {
        long cost = 0;
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (Roads.Lanes[i] == lanes || Roads.Highway[i]) continue;
            cost += RoadCost(i, lanes);
            if (BuildingAt[i] >= 0) cost += Specs.BulldozeCost;
        }
        return cost;
    }

    public bool PlaceRoad(Int2 a, Int2 b, byte lanes)
    {
        if (a.X != b.X && a.Y != b.Y || lanes is not (2 or 4 or 6) || !Grid.InBounds(a) || !Grid.InBounds(b))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        foreach (var c in Rect(a, b))
        {
            var id = BuildingAt[Grid.Index(c)];
            // a street may cross the highway but not run alongside it: every cell would become a junction
            var alongHighway = a.X == b.X && a.Y != b.Y && !Roads.Highway[Grid.Index(c)]
                && (HighwayAt(c + Dirs.Offsets[0]) || HighwayAt(c + Dirs.Offsets[2]));
            if (id >= 0 && Buildings[id]!.Kind != BuildingKind.Zoned || alongHighway)
            {
                Emit(SimEvent.Invalid);
                return false;
            }
        }
        if (!Budget.TrySpend(QuoteRoad(a, b, lanes)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (Roads.Lanes[i] == lanes || Roads.Highway[i]) continue;
            if (BuildingAt[i] >= 0) Demolish(BuildingAt[i]);
            Zones[i] = ZoneType.None;
            LowDensity[i] = false;
            Industry[i] = IndustryKind.None;
            Roads.Set(i, lanes);
        }
        AfterRoadsChanged();
        Emit(SimEvent.Built);
        return true;
    }

    private bool HighwayAt(Int2 c) => Grid.InBounds(c) && Roads.Highway[Grid.Index(c)];

    public bool Bulldoze(Int2 a, Int2 b)
    {
        long cost = 0;
        var ids = new HashSet<int>();
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (Roads.Lanes[i] > 0 && !Roads.Highway[i]) cost += Specs.BulldozeCost;
            if (BuildingAt[i] >= 0 && ids.Add(BuildingAt[i])) cost += Specs.BulldozeCost;
        }
        if (!Budget.TrySpend(cost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        var roadsChanged = false;
        foreach (var id in ids) Demolish(id);
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            Zones[i] = ZoneType.None;
            LowDensity[i] = false;
            Industry[i] = IndustryKind.None;
            if (Roads.Lanes[i] > 0 && !IsFixedGate(i) && !Roads.Highway[i])
            {
                Roads.Set(i, 0);
                roadsChanged = true;
            }
        }
        CityVersion++;
        if (roadsChanged) AfterRoadsChanged();
        return true;
    }

    /// <summary>Cycles two-way → one direction → the other → two-way along the whole straight run.</summary>
    public bool ToggleOneWay(Int2 cell)
    {
        if (!Roads.IsRoad(cell)) return false;
        var i = Grid.Index(cell);
        if (Roads.Highway[i]) return false;
        var horizontal = Roads.IsRoad(cell + Dirs.Offsets[0]) || Roads.IsRoad(cell + Dirs.Offsets[2]);
        var vertical = Roads.IsRoad(cell + Dirs.Offsets[1]) || Roads.IsRoad(cell + Dirs.Offsets[3]);
        if (Roads.IsIntersection(i)) return false;
        if (horizontal == vertical && horizontal) return false; // corner
        var (fwd, back) = horizontal || !vertical ? (Dir4.E, Dir4.W) : (Dir4.S, Dir4.N);
        var cur = Roads.OneWay[i];
        sbyte next = cur == -1 ? (sbyte)fwd : cur == (sbyte)fwd ? (sbyte)back : (sbyte)-1;

        foreach (var c in StraightRun(cell, fwd)) Roads.SetOneWay(Grid.Index(c), next);
        AfterRoadsChanged();
        return true;
    }

    private IEnumerable<Int2> StraightRun(Int2 start, Dir4 axis)
    {
        yield return start;
        foreach (var d in new[] { axis, axis.Opposite() })
        {
            var c = start + Dirs.Offsets[(int)d];
            while (Roads.IsRoad(c) && !Roads.IsIntersection(Grid.Index(c)) && i_isStraight(c, axis))
            {
                yield return c;
                c += Dirs.Offsets[(int)d];
            }
        }

        bool i_isStraight(Int2 c, Dir4 ax)
        {
            var side1 = Roads.IsRoad(c + Dirs.Offsets[((int)ax + 1) & 3]);
            var side2 = Roads.IsRoad(c + Dirs.Offsets[((int)ax + 3) & 3]);
            return !side1 && !side2;
        }
    }

    /// <summary>The land takes the new density at once, and so do buildings still at level 1; grown ones keep theirs and stop growing.</summary>
    public void PaintZone(Int2 a, Int2 b, ZoneType zone, bool low = false)
    {
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (Roads.Lanes[i] > 0 || Water[i]) continue;
            PaintZoneCell(i, zone, low);
        }
        CityVersion++;
    }

    private void PaintZoneCell(int i, ZoneType zone, bool low)
    {
        var id = BuildingAt[i];
        if (id >= 0)
        {
            var bld = Buildings[id]!;
            if (bld.Kind != BuildingKind.Zoned) return;
            if (bld.Zone != zone) Demolish(id);
            else if (zone != ZoneType.Industrial && bld.Level == 1 && bld.Low != low)
            {
                var wasMall = bld.IsMall;
                bld.Low = low;
                // a shop that becomes a mall opens full, like any new one; a mall that stops being one gets no more goods
                if (wasMall && !bld.IsMall) VoidDeliveries(id);
                else if (!wasMall && bld.IsMall) { bld.Stock = CommerceSpecs.StockCap(bld.Level); bld.OnTheWay = 0; }
            }
        }
        Zones[i] = zone;
        LowDensity[i] = low && zone is not (ZoneType.None or ZoneType.Industrial);
        // painting plain industry is the free path old callers use: it means factories, and leaves prepared land as it is
        Industry[i] = zone != ZoneType.Industrial ? IndustryKind.None : Industry[i] != IndustryKind.None ? Industry[i] : IndustryKind.Manufacturing;
    }

    /// <summary>The zoning of a rectangle, cell by cell from its top-left corner; unzoned land, roads and hand-placed buildings are left out.</summary>
    public List<ZoneCell> CopyZones(Int2 a, Int2 b)
    {
        var origin = new Int2(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y));
        var cells = new List<ZoneCell>();
        foreach (var c in Rect(a, b))
        {
            if (!Grid.InBounds(c)) continue;
            var i = Grid.Index(c);
            if (Zones[i] == ZoneType.None || !CanZone(c)) continue;
            cells.Add(new ZoneCell(new Int2(c.X - origin.X, c.Y - origin.Y), Zones[i], LowDensity[i], Industry[i]));
        }
        return cells;
    }

    /// <summary>Whether zoning may go on a cell: land, no road, nothing hand-placed on it.</summary>
    public bool CanZone(Int2 c) => Grid.InBounds(c) && IndustryCanTake(Grid.Index(c));

    /// <summary>What pasting costs: the industrial land prepared afresh. Homes and shops are zoned for nothing.</summary>
    public long QuotePasteZones(Int2 at, IReadOnlyList<ZoneCell> cells)
    {
        long cost = 0;
        foreach (var z in cells)
        {
            var c = at + z.Offset;
            if (z.Industry != IndustryKind.None && CanZone(c) && Industry[Grid.Index(c)] != z.Industry) cost += IndustrySpecs.PrepCost(z.Industry);
        }
        return cost;
    }

    /// <summary>Lays a copied zoning down with its top-left corner at <paramref name="at"/>, as if each cell were painted by hand; cells that cannot take zoning are skipped.</summary>
    public bool PasteZones(Int2 at, IReadOnlyList<ZoneCell> cells)
    {
        if (!Budget.TrySpend(QuotePasteZones(at, cells)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        foreach (var z in cells)
        {
            var c = at + z.Offset;
            if (!CanZone(c)) continue;
            var i = Grid.Index(c);
            if (z.Industry != IndustryKind.None) PrepareIndustryCell(i, z.Industry);
            else PaintZoneCell(i, z.Zone, z.Low);
        }
        CityVersion++;
        return true;
    }

    private bool IndustryCanTake(int i) =>
        Roads.Lanes[i] == 0 && !Water[i] && (BuildingAt[i] < 0 || Buildings[BuildingAt[i]]!.Kind == BuildingKind.Zoned);

    /// <summary>What preparing the rectangle for a kind of industry costs: every cell that is not that kind yet.</summary>
    public long QuoteIndustry(Int2 a, Int2 b, IndustryKind kind)
    {
        long cost = 0;
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (IndustryCanTake(i) && Industry[i] != kind) cost += IndustrySpecs.PrepCost(kind);
        }
        return cost;
    }

    /// <summary>Prepares land for one kind of industry, paid up front; whatever grew there under another use is cleared.</summary>
    public bool PaintIndustry(Int2 a, Int2 b, IndustryKind kind)
    {
        if (kind == IndustryKind.None)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(QuoteIndustry(a, b, kind)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (IndustryCanTake(i)) PrepareIndustryCell(i, kind);
        }
        CityVersion++;
        return true;
    }

    private void PrepareIndustryCell(int i, IndustryKind kind)
    {
        if (Industry[i] == kind) return;
        if (BuildingAt[i] >= 0) Demolish(BuildingAt[i]);
        Zones[i] = ZoneType.Industrial;
        LowDensity[i] = false;
        Industry[i] = kind;
    }

    /// <summary>Whether one cell of a hand-placed lot is free: no road, water or other hand-placed building (zoned ones give way).</summary>
    public bool CanBuildOn(Int2 c)
    {
        if (!Grid.InBounds(c) || Roads.IsRoad(c) || Water[Grid.Index(c)]) return false;
        var id = BuildingAt[Grid.Index(c)];
        return id < 0 || Buildings[id]!.Kind == BuildingKind.Zoned;
    }

    public bool PlaceUtility(Int2 cell, BuildingKind kind)
    {
        if (kind == BuildingKind.Zoned) return false;
        if (!CanPlace(cell, kind))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        var size = Specs.Size(kind);
        var cells = Lot(cell, size).ToList();
        if (!Budget.TrySpend(Specs.UtilityCost(kind)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        foreach (var c in cells)
        {
            var i = Grid.Index(c);
            if (BuildingAt[i] >= 0) Demolish(BuildingAt[i]);
            Zones[i] = ZoneType.None;
            LowDensity[i] = false;
            Industry[i] = IndustryKind.None;
        }
        var b = NewBuilding(cell, kind, ZoneType.None, size);
        foreach (var c in cells) BuildingAt[Grid.Index(c)] = b.Id;
        b.AccessCell = FindAccess(b);
        RecomputeUtilities();
        RecomputeCivic();
        Emit(SimEvent.Built);
        return true;
    }

    public void TakeLoan()
    {
        if (Budget.TakeLoan()) Emit(SimEvent.LoanTaken);
        else Emit(SimEvent.Invalid);
    }

    public void RepayLoan()
    {
        if (!Budget.RepayLoan()) Emit(SimEvent.NotEnoughMoney);
    }

    private Building NewBuilding(Int2 cell, BuildingKind kind, ZoneType zone, int size)
    {
        var id = _freeBuildingIds.Count > 0 ? _freeBuildingIds.Pop() : Buildings.Count;
        var b = new Building { Id = id, Cell = cell, Kind = kind, Zone = zone, Size = size, Seed = Rng.Next(), LastCollectedDay = Clock.Day };
        if (id == Buildings.Count) Buildings.Add(b);
        else Buildings[id] = b;
        CityVersion++;
        return b;
    }

    /// <summary>Removes a building: residents move away, employees lose their jobs.</summary>
    internal void Demolish(int id)
    {
        var b = Buildings[id];
        if (b is null) return;
        EvictOccupants(b);
        if (b.IsMall) VoidDeliveries(id);
        if (b.IsMall) ForgetMall(id);
        for (var dy = 0; dy < b.Size; dy++)
        for (var dx = 0; dx < b.Size; dx++)
            BuildingAt[Grid.Index(b.Cell.X + dx, b.Cell.Y + dy)] = -1;
        Buildings[id] = null;
        _freeBuildingIds.Push(id);
        if (b.Kind is BuildingKind.MetroStation or BuildingKind.MetroPortal) RemoveMetroStation(b);
        if (b.Kind == BuildingKind.GarbageDump) RecallTrucks(id);
        if (b.Kind == BuildingKind.PoliceStation) RecallPatrols(id);
        if (b.Kind is BuildingKind.FireStation or BuildingKind.Clinic) RecallResponders(id);
        CityVersion++;
        if (b.Kind is BuildingKind.PowerPlant or BuildingKind.WaterPump or BuildingKind.SewagePlant) RecomputeUtilities();
        if (IsCivic(b.Kind) || Specs.LandEffect(b.Kind).Radius > 0) RecomputeCivic();
    }

    private void EvictOccupants(Building b)
    {
        if (b.Kind != BuildingKind.Zoned || b.Occupants == 0) return;
        var p = People;
        for (var r = 0; r < p.Capacity; r++)
        {
            if (!p.Alive[r]) continue;
            if (p.Home[r] == b.Id) RemoveResident(r);
            else if (p.Job[r] == b.Id)
            {
                if (p.Home[r] == Residents.Outside) RemoveResident(r);
                else
                {
                    p.Job[r] = Residents.None;
                    p.LastDrive[r] = 0;
                }
            }
        }
        b.Occupants = 0;
    }

    private void RemoveResident(int r)
    {
        var p = People;
        if (p.Job[r] >= 0 && Buildings[p.Job[r]] is { } job) job.Occupants--;
        if (p.Home[r] >= 0 && Buildings[p.Home[r]] is { } home) home.Occupants--;
        p.Remove(r);
    }
}
