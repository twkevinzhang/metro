namespace OpenCity.Sim;

/// <summary>One door of a building: the road cell before it, the side of that cell the building is on, and whether cars get in and out there too.</summary>
/// <param name="OnFoot">It opens on to a walkway: only the fire engine, the ambulance and the police come to it, and stop in the street.</param>
public readonly record struct Doorway(int Cell, int Side, bool Cars, bool OnFoot = false)
{
    public Footing Foot => new(Cell, Side);
}

/// <summary>What goes for a building with several doors, the main one first. None at all when it has no street.</summary>
public static class Doors
{
    /// <summary>The doors vehicles pick from. Where none can be driven into they stop in the street before any of them; none at all where all are on walkways.</summary>
    public static Doorway[] ForCars(Doorway[] doors) => ForDuty(Array.Exists(doors, d => d.OnFoot) ? Array.FindAll(doors, d => !d.OnFoot) : doors);

    /// <summary>Whether a building has a street, but none that cars may drive on.</summary>
    public static bool OnlyOnFoot(Doorway[] doors) => doors.Length > 0 && Array.TrueForAll(doors, d => d.OnFoot);

    /// <summary>The same for those on duty, who also drive on walkways.</summary>
    public static Doorway[] ForDuty(Doorway[] doors)
    {
        var n = 0;
        foreach (var d in doors) if (d.Cars) n++;
        if (n == doors.Length) return doors;
        return n > 0 ? Array.FindAll(doors, d => d.Cars) : Array.ConvertAll(doors, d => d with { Side = -1 });
    }

    /// <summary>For a building that is known to have but this one road cell at its door, -1 for none.</summary>
    public static Doorway[] Only(Int2 cell, int size, int road) => road < 0 ? [] : [new(road, SideOf(cell, size, road), true)];

    /// <summary>A place in the street that has no door, such as a gate of the city.</summary>
    public static Doorway[] Street(int road) => road < 0 ? [] : [new(road, -1, true)];

    /// <summary>The side of a road cell that a square lot is on, -1 when it is not beside it.</summary>
    public static int SideOf(Int2 cell, int size, int road)
    {
        for (var d = 0; road >= 0 && d < 4; d++)
            if (Grid.FromIndex(road) + Dirs.Offsets[d] is var at && at.X >= cell.X && at.Y >= cell.Y && at.X < cell.X + size && at.Y < cell.Y + size) return d;
        return -1;
    }

    /// <summary>The quickest drive from any of these doors to any of those, +inf without one.</summary>
    public static float Seconds(this ITravelTimes drives, Doorway[] from, Doorway[] to) => drives.Quickest(from, to).Seconds;

    /// <summary>The same, and the two doors it is between: the first of each where there is none. Of two alike it is the one that comes first.</summary>
    /// <param name="wait">Physics seconds it takes to get out of a door, if they are to count.</param>
    public static (Doorway From, Doorway To, float Seconds) Quickest(this ITravelTimes drives, Doorway[] from, Doorway[] to, Func<int, float>? wait = null)
    {
        if (from.Length == 0 || to.Length == 0) return (from.Length > 0 ? from[0] : Nowhere, to.Length > 0 ? to[0] : Nowhere, float.PositiveInfinity);
        var best = (From: from[0], To: to[0], Seconds: float.PositiveInfinity);
        foreach (var a in from)
        {
            var out_ = wait?.Invoke(a.Cell) ?? 0;
            foreach (var b in to)
                if (drives.TravelSeconds(a.Cell, b.Cell) + out_ is var t && t < best.Seconds) best = (a, b, t);
        }
        return best;
    }

    private static readonly Doorway Nowhere = new(-1, -1, false);

    /// <summary>Whether a road cell is at one of the doors.</summary>
    public static bool At(this Doorway[] doors, int cell)
    {
        foreach (var d in doors) if (d.Cell == cell) return true;
        return false;
    }
}
