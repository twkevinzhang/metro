namespace OpenCity.Sim;

/// <summary>Metro works as the player orders and pays for them; the lines run in <see cref="MetroService"/>.</summary>
public sealed partial class SimWorld
{
    public int TrainsOut => Transit.Metro.TrainsOut;
    public int MaxTrainLoad => Transit.Metro.MaxLoad;
    /// <inheritdoc cref="MetroService.TripsInProgress"/>
    public int MetroTripsInProgress => Transit.Metro.TripsInProgress;
    /// <inheritdoc cref="MetroService.RidersGaveUp"/>
    public int MetroRidersGaveUp => Transit.Metro.RidersGaveUp;

    // ---- player actions ----

    /// <summary>Pays for metro works in cash or with a bond; false (and the player is told) when that is not possible.</summary>
    internal bool Pay(long cost, bool bond)
    {
        if (cost <= 0 || (bond ? Budget.IssueBond(cost) : Budget.TrySpend(cost))) return true;
        Emit(SimEvent.NotEnoughMoney);
        return false;
    }

    /// <summary>Whether a station may stand here, money aside.</summary>
    public bool CanPlaceStation(Int2 cell) =>
        MetroOpen && CanPlace(cell, BuildingKind.MetroStation);

    /// <summary>Lines whose track passes under this cell.</summary>
    public List<int> MetroLinesUnder(Int2 cell) => Transit.Metro.LinesUnder(cell);

    public bool PlaceStation(Int2 cell, bool bond = false)
    {
        if (!CanPlaceStation(cell))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!BuildMetro(MetroNetwork.StationCost, bond, () => Transit.Metro.AddStation(PutStop(cell, BuildingKind.MetroStation).Id, Clock.PhysicsSeconds))) return false;
        Emit(SimEvent.Built);
        return true;
    }

    private Building PutStop(Int2 cell, BuildingKind kind)
    {
        var i = Grid.Index(cell);
        if (BuildingAt[i] >= 0) Demolish(BuildingAt[i]);
        _land.Clear(i);
        var b = NewBuilding(cell, kind, ZoneType.None, 1);
        Occupy(i, b.Id);
        OpenDoors(b);
        Transit.Metro.CountBoardings(b.Id, b.BoardingState);
        // it opens at once if the street has power and water
        RecomputeUtilities();
        return b;
    }

    private MetroPlan? PlanLine(Int2[] stations, bool loop) => MetroOpen && StopsUnder(stations) is { } ids ? Transit.Metro.Plan(ids, loop) : null;

    private MetroPlan? PlanExtension(int lineId, Int2[] way) => StopsUnder(way) is { } ids ? Transit.Metro.PlanExtension(lineId, ids) : null;

    /// <summary>Price of a new line: each station-to-station hop that no line tunnels yet, by its length in cells, the portals it needs, and the first trains. 0 when the line is not valid.</summary>
    public long QuoteMetroLine(Int2[] stations, bool loop) => PlanLine(stations, loop)?.Works.Cost ?? 0;

    /// <summary>What a new line would add to the daily expenses. 0 when the line is not valid.</summary>
    public long QuoteMetroLineDaily(Int2[] stations, bool loop) => PlanLine(stations, loop)?.Works.Daily ?? 0;

    /// <summary>Riders a day whose fares would carry a new line together with its stations that no line serves yet. 0 when the line is not valid.</summary>
    public int QuoteMetroLineBreakEven(Int2[] stations, bool loop) => PlanLine(stations, loop)?.Works.BreakEven ?? 0;

    /// <summary>New line through existing stations, in order; a free cell on the edge of the map as its first or last stop becomes a portal. A loop carries on from the last station to the first; otherwise trains turn round at the ends.</summary>
    public bool CreateMetroLine(Int2[] stations, bool loop, bool bond = false)
    {
        if (PlanLine(stations, loop) is not { } plan || Metro.Lines.Count >= MetroNetwork.MaxLines)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!BuildMetro(plan.Works.Cost, bond, () =>
        {
            BuildPortals(plan.Stops);
            Transit.Metro.Open(plan, Clock.PhysicsSeconds);
        })) return false;
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>Lines that stop short at this station and can be drawn on from it.</summary>
    public List<int> LinesEndingAt(Int2 cell) => BuildingOn(cell) is { } s ? Transit.Metro.LinesEndingAt(s.Id) : [];

    /// <summary>What drawing a line on would cost: the new tunnels and portal, no trains. Null when it cannot be done.</summary>
    public MetroWorks? QuoteMetroExtension(int lineId, Int2[] way) => PlanExtension(lineId, way)?.Works;

    /// <summary>Draws a line on from one of its ends; its colour and its trains stay, and only what is new is paid for.</summary>
    public bool ExtendMetroLine(int lineId, Int2[] way, bool bond = false)
    {
        if (PlanExtension(lineId, way) is not { } plan)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!BuildMetro(plan.Works.Cost, bond, () =>
        {
            BuildPortals(plan.Stops);
            Transit.Metro.Extend(lineId, plan, Clock.PhysicsSeconds);
        })) return false;
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>Each train added is bought, each one taken away is sold for <see cref="MetroNetwork.TrainResale"/>.</summary>
    public void SetMetroTrains(int lineId, int count, bool bond = false)
    {
        if (Metro.Line(lineId) is not { } line) return;
        count = Math.Clamp(count, MetroNetwork.MinTrains, MetroNetwork.MaxTrains);
        var more = count - line.Trains;
        if (more < 0) SellTrains(-more);
        BuildMetro((long)more * MetroNetwork.TrainCost, bond, () => Transit.Metro.SetTrains(lineId, count, Clock.PhysicsSeconds));
    }

    /// <summary>What is lost when the line is deleted. 0 when there is no such line.</summary>
    public long MetroLineWorth(int lineId) => Metro.Line(lineId) is { } line ? Metro.Worth(line) : 0;

    public void DeleteMetroLine(int lineId) => Transit.Metro.DeleteLine(lineId, Clock.PhysicsSeconds);

    /// <summary>A two-station back-and-forth line; fails when the two are already joined directly.</summary>
    public bool ConnectMetro(Int2 a, Int2 b)
    {
        if (BuildingOn(a) is not { Kind: BuildingKind.MetroStation } sa || BuildingOn(b) is not { Kind: BuildingKind.MetroStation } sb || sa.Id == sb.Id || Metro.Connected(sa.Id, sb.Id))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        return CreateMetroLine([a, b], false);
    }

    /// <summary>All trains for drawing, interpolated along their tunnels.</summary>
    public void SnapshotTrains(List<MetroTrainView> into) => Transit.Metro.Snapshot(into, Clock.PhysicsSeconds);

    // ---- the city's clock ----

    private void StepMetro() => Transit.Metro.Step(Clock.PhysicsSeconds);

    private void MetroMinute() => Transit.Metro.Minute(Clock.PhysicsSeconds);

    private void MetroDaily(ref long income, ref long expense)
    {
        var day = Transit.Metro.CloseDay();
        income += day.Income;
        expense += day.Expense;
    }
}
