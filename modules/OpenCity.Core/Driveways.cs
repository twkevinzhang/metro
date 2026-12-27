namespace OpenCity.Sim;

/// <summary>Where the cars of a building cross the pavement: in and out side by side, keeping right.</summary>
public static class Driveways
{
    /// <summary>Metres across: one lane in and one out. Those of a bus depot and a coach terminal are wider.</summary>
    public const float Width = 7.4f, BusWidth = 14f;
    /// <summary>Metres from the middle of a driveway to that of either of its lanes.</summary>
    public const float LaneAt = 1.75f, BusLaneAt = 3.5f;
    /// <summary>Metres that a driveway is moved off the middle of its road cell, which leaves the middle to those on foot; a wide one as far as the cell goes.</summary>
    public const float Aside = 6.5f, BusAside = Grid.CellMeters / 2 - BusWidth / 2;

    /// <summary>
    /// Metres from the middle of a road cell to the middle of the driveway on one side of it, counted the way
    /// <c>(side + 1) &amp; 3</c>. It is moved to where the same street runs straight on, so that nobody turns in from a junction or
    /// out into one, and stays in the middle where it does so neither way: opposite a dead end, on a bend, between two junctions.
    /// </summary>
    public static float Offset(RoadNetwork roads, int cell, int side, bool buses = false)
    {
        if (side < 0 || roads.IsIntersection(cell) || roads.IsBend(cell, out _, out _)) return 0;
        var aside = buses ? BusAside : Aside;
        return RunsOn(roads, cell, (side + 1) & 3) ? aside : RunsOn(roads, cell, (side + 3) & 3) ? -aside : 0;
    }

    private static bool RunsOn(RoadNetwork roads, int cell, int dir)
    {
        var link = RoadNetwork.LinkId(cell, dir);
        var next = roads.Neighbor(cell, dir);
        return next >= 0 && roads.IsRoad(next) && roads.Level(link) == 0 && !roads.IsIntersection(next) && !roads.IsBend(next, out _, out _);
    }
}
