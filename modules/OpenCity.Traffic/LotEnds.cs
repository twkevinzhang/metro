namespace OpenCity.Sim;

/// <summary>
/// Where a vehicle leaves its trip's first road cell from and where it goes at the last: the side of the cell with the building, and the
/// number of the building that stood there when it was sent. A side of -1 is the street itself.
/// </summary>
/// <param name="Leaves">It drives off the map where it is going, in place of standing there.</param>
public readonly record struct LotEnds(int FromSide, int FromLot, int ToSide, int ToLot, bool Leaves)
{
    public static readonly LotEnds Street = new(-1, -1, -1, -1, false);

    /// <summary>For one that goes back into the building it came out of.</summary>
    public LotEnds Back => new(FromSide, FromLot, FromSide, FromLot, false);

    public LotEnds Into(int side, int lot) => this with { ToSide = side, ToLot = lot };
}
