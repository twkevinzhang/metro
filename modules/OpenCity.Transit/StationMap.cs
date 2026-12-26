namespace OpenCity.Sim;

/// <summary>A stop of the metro: a station, or the portal where a line leaves the map.</summary>
/// <param name="AccessCell">The road cell at its door, or -1.</param>
/// <param name="Side">The side of that cell it is on.</param>
internal readonly record struct Station(int Id, Int2 Cell, bool IsPortal, int AccessCell, int Side)
{
    /// <summary>Where people step out of it.</summary>
    public Footing Door => new(AccessCell, Side);
}

/// <summary>Where the stations stand. Looked up each time: a station can move, and new streets give it another door.</summary>
internal sealed class StationMap(IBuildings buildings)
{
    /// <summary>A station or portal; both are stops of a line.</summary>
    public Station? Stop(int id) =>
        buildings.Exists(id) && buildings.Lot(id) is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal } b
            ? new Station(id, b.Cell, b.Kind == BuildingKind.MetroPortal, b.AccessCell, SideOf(b)) : null;

    private static int SideOf(Lot b)
    {
        for (var d = 0; b.AccessCell >= 0 && d < 4; d++)
            if (Grid.FromIndex(b.AccessCell) + Dirs.Offsets[d] is var at && at.X >= b.Cell.X && at.Y >= b.Cell.Y && at.X < b.Cell.X + b.Size && at.Y < b.Cell.Y + b.Size) return d;
        return -1;
    }

    /// <summary>A station, which people in the city can walk to; not a portal.</summary>
    public Station? Station(int id) => Stop(id) is { IsPortal: false } s ? s : null;

    public bool IsPortal(int id) => Stop(id) is { IsPortal: true };

    /// <summary>Where a stop stands, or is to stand (see <see cref="MetroNetwork.PlannedPortal"/>).</summary>
    public Int2 Cell(int id) => id < 0 ? Grid.FromIndex(~id) : buildings.Lot(id).Cell;

    /// <summary>Whether someone at this end of a trip can walk to the stop: from outside that is every portal, from within the city never one.</summary>
    public bool OnFoot(int cell, int stop) =>
        cell == RidePlan.OffMap ? IsPortal(stop)
            : Station(stop) is { } s && s.Cell.ManhattanTo(Grid.FromIndex(cell)) <= MetroNetwork.WalkRadiusCells;
}

/// <summary>How long people walk to and from the stops: along the streets, or without anybody to tell that, as the crow flies.</summary>
internal sealed class Walk(IFootways? feet)
{
    /// <summary>Physics seconds on foot between a door and a station; nobody walks beyond the edge of the map.</summary>
    public float Seconds(Footing at, Station station) =>
        at.Cell == RidePlan.OffMap ? 0 : feet is null || station.AccessCell < 0 ? Straight(at.Cell, Grid.Index(station.Cell)) : feet.Seconds(at, station.Door);

    /// <summary>The same between a door and a bus stop.</summary>
    public float Seconds(Footing at, int stop) => at.Cell == RidePlan.OffMap ? 0 : feet?.Seconds(at, stop) ?? Straight(at.Cell, stop);

    public float SetOut(Footing from, Station to, double now) =>
        from.Cell == RidePlan.OffMap ? 0 : feet is null || to.AccessCell < 0 ? Straight(from.Cell, Grid.Index(to.Cell)) : feet.SetOut(from, to.Door, now);

    public float SetOut(Station from, Footing to, double now) =>
        to.Cell == RidePlan.OffMap ? 0 : feet is null || from.AccessCell < 0 ? Straight(Grid.Index(from.Cell), to.Cell) : feet.SetOut(from.Door, to, now);

    public float SetOut(Footing from, Footing to, double now) => from.Cell == RidePlan.OffMap || to.Cell == RidePlan.OffMap ? 0 : feet?.SetOut(from, to, now) ?? Straight(from.Cell, to.Cell);

    private static float Straight(int a, int b) => Grid.FromIndex(a).ManhattanTo(Grid.FromIndex(b)) * Grid.CellMeters / MetroNetwork.WalkSpeed;
}
