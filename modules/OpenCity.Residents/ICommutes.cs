namespace OpenCity.Sim;

/// <summary>How somebody would get to work, and the game minutes that takes from door to door.</summary>
/// <param name="Money">What it costs besides, in as many minutes as the money is worth to them.</param>
public readonly record struct CommuteChoice(ShopMode By, float Minutes, float Money = 0)
{
    /// <summary>What people go by when they weigh one job against another.</summary>
    public float Cost => Minutes + Money;
}

/// <summary>What the way from a home to a firm would take. Both are buildings; somebody whose home is <see cref="Residents.Outside"/> comes in from beyond the map.</summary>
public interface ICommutes
{
    /// <summary>Whether people need a space to drive somewhere, so that there may be firms nobody new can get to.</summary>
    bool CountsSpaces { get; }

    /// <summary>Cells (Manhattan) to a firm that somebody may walk to work, at the very most.</summary>
    int WalkCells => ResidentSpecs.WalkCells;

    /// <summary>Whether somebody new could count on a space at a firm or near it, or at a car park with a ride on to it.</summary>
    bool MayDriveTo(int firm);

    /// <summary>The way they would choose of a morning; +inf minutes when there is none.</summary>
    /// <param name="resident">Who it is: whoever drives to a firm already has a space there.</param>
    /// <param name="jam">How many times as long as it looks now the drive would take.</param>
    CommuteChoice Choose(int resident, int home, int firm, bool carFree, float jam);

    /// <summary>Game minutes to park, which count when people choose but not in what a trip is found to have taken.</summary>
    float ParkingMinutes { get; }

    /// <summary>What it costs somebody to get to the firm they work at the way they do, in as many minutes as the money is worth.</summary>
    /// <param name="minutes">What that took them, door to door.</param>
    float MoneyFor(int resident, ShopMode by, float minutes);

    /// <summary>Somebody has got a job there and will come this way: whoever drives, if only to a car park, is promised a space.</summary>
    void Took(int resident, int firm, ShopMode by);

    /// <summary>The way somebody new from outside would come to a firm, null when there is none.</summary>
    CommuteChoice? ComesFromOutside(int firm);

    /// <summary>Game minutes at the wheel as the roads are now, or +inf.</summary>
    float DriveMinutes(int home, int firm);

    /// <summary>Everywhere a train or a bus from near this home goes, the soonest reached first.</summary>
    IReadOnlyList<RideEnd> RidesFrom(int home);
}
