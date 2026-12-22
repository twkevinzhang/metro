namespace OpenCity.Sim;

/// <summary>A stop of the metro: a station, or the portal where a line leaves the map.</summary>
/// <param name="AccessCell">The road cell at its door, or -1.</param>
internal readonly record struct Station(int Id, Int2 Cell, bool IsPortal, int AccessCell);

/// <summary>Where the stations stand. Looked up each time: a station can move, and new streets give it another door.</summary>
internal sealed class StationMap(IBuildings buildings)
{
    /// <summary>A station or portal; both are stops of a line.</summary>
    public Station? Stop(int id) =>
        buildings.Exists(id) && buildings.Lot(id) is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal } b
            ? new Station(id, b.Cell, b.Kind == BuildingKind.MetroPortal, b.AccessCell) : null;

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

internal static class Walk
{
    /// <summary>Physics seconds on foot between a cell and a stop; nobody walks beyond the edge of the map.</summary>
    public static float Seconds(int cell, Int2 stop) =>
        cell == RidePlan.OffMap ? 0 : stop.ManhattanTo(Grid.FromIndex(cell)) * Grid.CellMeters / MetroNetwork.WalkSpeed;

    public static float Seconds(int a, int b) =>
        Grid.FromIndex(a).ManhattanTo(Grid.FromIndex(b)) * Grid.CellMeters / MetroNetwork.WalkSpeed;
}
