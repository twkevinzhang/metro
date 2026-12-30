namespace OpenCity.Sim;

/// <summary>What meets a street cell on one side: nothing, a street people walk on along, or a road that is in their way.</summary>
internal enum Arm { None, Street, Shut }

/// <summary>Which streets people walk along, and where one leads on to the next.</summary>
internal static class OnFootNetwork
{
    /// <summary>Whether people walk along this street.</summary>
    /// <param name="byRamps">Also where a ramp to the deck runs beside it: one gets through there, but there is no pavement to be seen on.</param>
    public static bool Walkable(this RoadNetwork roads, int cell, bool byRamps = false) =>
        cell is >= 0 and < Grid.CellCount && roads.IsRoad(cell) && !roads.IsRamp(cell) && (byRamps || !roads.IsBeside(cell))
        && (roads.IsOverpass(cell) || !roads.Highway[cell] && roads.Climbs(cell) < 0);

    public static Arm ArmOf(this RoadNetwork roads, int cell, int d, bool byRamps = false)
    {
        // what passes overhead is in nobody's way
        if (roads.IsOverpass(cell) && ((roads.Climbs(cell) ^ d) & 1) == 0) return Arm.None;
        var next = roads.Neighbor(cell, d);
        if (next < 0) return Grid.Neighbor(cell, d) < 0 ? Arm.Shut : Arm.None;
        // beside a walkway the highway and ramps are no more than a wall
        if (!roads.IsRoad(next) || !roads.Meets(cell, next)) return Arm.None;
        if (!roads.Walkable(next, byRamps) || roads.IsOverpass(next) && ((roads.Climbs(next) ^ d) & 1) == 0) return Arm.Shut;
        // nobody gets across beside a ramp
        if ((roads.IsBeside(cell) || roads.IsBeside(next)) && !roads.LinkExists(RoadNetwork.LinkId(cell, d)) && !roads.LinkExists(RoadNetwork.LinkId(next, d ^ 2))) return Arm.Shut;
        return Arm.Street;
    }
}
