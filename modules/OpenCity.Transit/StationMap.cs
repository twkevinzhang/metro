namespace OpenCity.Sim;

/// <summary>A stop of the metro: a station, or the portal where a line leaves the map.</summary>
/// <param name="Doors">Where people step in and out of it; none without a street.</param>
internal readonly record struct Station(int Id, Int2 Cell, bool IsPortal, Doorway[] Doors)
{
    /// <summary>The road cell at its main door, or -1.</summary>
    public int AccessCell => Doors is [var main, ..] ? main.Cell : -1;
}

/// <summary>Where the stations stand. Looked up each time: a station can move, and new streets give it another door.</summary>
internal sealed class StationMap(IBuildings buildings, IFootways? feet = null)
{
    /// <summary>A station or portal; both are stops of a line.</summary>
    public Station? Stop(int id) =>
        buildings.Exists(id) && buildings.Lot(id) is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal } b
            ? new Station(id, b.Cell, b.Kind == BuildingKind.MetroPortal, b.Doors) : null;

    /// <summary>A station, which people in the city can walk to; not a portal.</summary>
    public Station? Station(int id) => Stop(id) is { IsPortal: false } s ? s : null;

    /// <summary>Without power or water nobody gets into a station. Whoever is on a train still gets out.</summary>
    public bool IsOpen(int id) => buildings.HasUtilities(id);

    public bool IsPortal(int id) => Stop(id) is { IsPortal: true };

    /// <summary>Where a stop stands, or is to stand (see <see cref="MetroNetwork.PlannedPortal"/>).</summary>
    public Int2 Cell(int id) => id < 0 ? Grid.FromIndex(~id) : buildings.Lot(id).Cell;

    /// <summary>Whether someone at this end of a trip can walk to the stop: from outside that is every portal, from within the city never one, nor a station that is shut.</summary>
    public bool OnFoot(Doorsteps from, int stop)
    {
        if (from.Cell == RidePlan.OffMap) return IsPortal(stop);
        if (Station(stop) is not { } s || !IsOpen(stop)) return false;
        for (var i = 0; i < from.Count; i++)
            if (from[i].Cell >= 0 && Reaches(from[i], s)) return true;
        return false;
    }

    private bool Reaches(Footing from, in Station s)
    {
        var cells = s.Cell.ManhattanTo(Grid.FromIndex(from.Cell));
        if (cells <= MetroNetwork.WalkRadiusCells) return true;
        if (cells > feet.Most(MetroNetwork.WalkRadiusCells)) return false;
        foreach (var door in s.Doors)
            if (WalkReach.Within(cells, MetroNetwork.WalkRadiusCells, feet!.OnWalkways(from, door.Foot))) return true;
        return false;
    }
}

/// <summary>How long people walk to and from the stops: along the streets, or without anybody to tell that, as the crow flies.</summary>
internal sealed class Walk(IFootways? feet)
{
    /// <inheritdoc cref="WalkReach.Most"/>
    public int Most(int cells) => feet.Most(cells);

    /// <inheritdoc cref="WalkReach.Within(IFootways?, Footing, Footing, int)"/>
    public bool Within(Footing from, Footing to, int most) => feet.Within(from, to, most);

    /// <summary>Physics seconds on foot between a door and a station; nobody walks beyond the edge of the map.</summary>
    public float Seconds(Doorsteps at, Station station) =>
        at.Cell == RidePlan.OffMap ? 0 : feet is null || station.Doors.Length == 0 ? Straight(at, Grid.Index(station.Cell)) : feet.Seconds(at, station.Doors);

    /// <summary>The same between a door and a bus stop.</summary>
    public float Seconds(Doorsteps at, int stop) => at.Cell == RidePlan.OffMap ? 0 : feet?.Seconds(at, stop) ?? Straight(at, stop);

    /// <summary>Somebody sets out for a station.</summary>
    public (float Seconds, WalkEnd From, WalkEnd To) SetOut(Doorsteps from, WalkEndKind kind, Station to, double now)
    {
        var (seconds, left, reached) = SetOut(from, to.Doors, now);
        if (from.Cell != RidePlan.OffMap && (feet is null || to.Doors.Length == 0)) seconds = Straight(from, Grid.Index(to.Cell));
        return (seconds, new(kind, left.Cell, left.Side), new(WalkEndKind.Station, to.Id, reached.Side));
    }

    /// <summary>Somebody comes out of a station.</summary>
    public (float Seconds, WalkEnd From, WalkEnd To) SetOut(Station from, Doorsteps to, WalkEndKind kind, double now)
    {
        var (seconds, left, reached) = SetOut(from.Doors, to, now);
        if (to.Cell != RidePlan.OffMap && (feet is null || from.Doors.Length == 0)) seconds = Straight(to, Grid.Index(from.Cell));
        return (seconds, new(WalkEndKind.Station, from.Id, left.Side), new(kind, reached.Cell, reached.Side));
    }

    /// <summary>Somebody walks to a stop, or away from one.</summary>
    public (float Seconds, Footing Left, Footing Reached) SetOut(Doorsteps from, Doorsteps to, double now)
    {
        Footing left = from.Count > 0 ? from[0] : new(-1), reached = to.Count > 0 ? to[0] : new(-1);
        if (from.Cell == RidePlan.OffMap || to.Cell == RidePlan.OffMap) return (0, left, reached);
        if (feet is not null) return (feet.SetOut(from, to, now, out left, out reached), left, reached);
        return (from.Count == 0 || to.Count == 0 ? 0 : from.Count == 1 ? Straight(to, from.Cell) : Straight(from, to.Cell), left, reached);
    }

    /// <summary>From whichever door is nearest.</summary>
    private static float Straight(Doorsteps a, int b)
    {
        var least = int.MaxValue;
        for (var i = 0; i < a.Count; i++) least = Math.Min(least, Grid.FromIndex(a[i].Cell).ManhattanTo(Grid.FromIndex(b)));
        return least == int.MaxValue ? float.PositiveInfinity : least * Grid.CellMeters / MetroNetwork.WalkSpeed;
    }
}
