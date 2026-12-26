namespace OpenCity.Sim;

/// <summary>How somebody would get to work, and the game minutes that takes from door to door.</summary>
public readonly record struct CommuteChoice(ShopMode By, float Minutes);

/// <summary>What the way from a home to a firm would take. Both are buildings.</summary>
public interface ICommutes
{
    /// <summary>The way they would choose of a morning; +inf minutes when there is none.</summary>
    /// <param name="jam">How many times as long as it looks now the drive would take.</param>
    CommuteChoice Choose(int home, int firm, bool carFree, float jam);

    /// <summary>Game minutes at the wheel as the roads are now, or +inf.</summary>
    float DriveMinutes(int home, int firm);

    /// <summary>Everywhere a train or a bus from near this home goes, the soonest reached first.</summary>
    IReadOnlyList<RideEnd> RidesFrom(int home);
}
