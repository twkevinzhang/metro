namespace OpenCity.Sim;

/// <summary>How somebody would get to work, and the game minutes that takes from door to door.</summary>
public readonly record struct CommuteChoice(ShopMode By, float Minutes);

/// <summary>What the way from a home to a firm would take. Both are buildings.</summary>
public interface ICommutes
{
    /// <summary>Whether people need a space to drive somewhere, so that there may be firms nobody new can get to.</summary>
    bool CountsSpaces { get; }

    /// <summary>Whether somebody new could count on a space at a firm or near it.</summary>
    bool MayDriveTo(int firm);

    /// <summary>The way they would choose of a morning; +inf minutes when there is none.</summary>
    /// <param name="resident">Who it is: whoever drives to a firm already has a space there.</param>
    /// <param name="jam">How many times as long as it looks now the drive would take.</param>
    CommuteChoice Choose(int resident, int home, int firm, bool carFree, float jam);

    /// <summary>Somebody has got a job there and will come this way: whoever drives is promised a space.</summary>
    void Took(int resident, int firm, ShopMode by);

    /// <summary>How somebody from outside would come to a firm, null when they could not.</summary>
    ShopMode? ComesFromOutside(int firm);

    /// <summary>Game minutes at the wheel as the roads are now, or +inf.</summary>
    float DriveMinutes(int home, int firm);

    /// <summary>Everywhere a train or a bus from near this home goes, the soonest reached first.</summary>
    IReadOnlyList<RideEnd> RidesFrom(int home);
}
