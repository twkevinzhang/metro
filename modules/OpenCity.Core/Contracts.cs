namespace OpenCity.Sim;

/// <summary>How long drives take just now, in physics seconds. Asking may settle the answer until the next refresh, so a caller must not ask more or less often than it needs to.</summary>
public interface ITravelTimes
{
    /// <summary>Estimated travel seconds between two road cells, or +inf.</summary>
    float TravelSeconds(int from, int to);
    /// <summary>Link to take from one road cell toward another, or -1 if unreachable.</summary>
    int NextLink(int from, int to);
    /// <summary>The same for somebody who has just driven a link: where roads pass over each other it matters which way he comes from.</summary>
    int NextAfter(int link, int to) => NextLink(Grid.Neighbor(RoadNetwork.LinkFrom(link), RoadNetwork.LinkDir(link)), to);
    float LinkCost(int link);
}

/// <summary>What a building is and where it stands. Changed roads give it another access cell and a move another cell, so look it up each time instead of keeping a copy.</summary>
public readonly record struct Lot(int Id, int Seed, Int2 Cell, int Size, BuildingKind Kind, ZoneType Zone, IndustryKind Industry, bool Low, int AccessCell, Doorway[]? AllDoors = null)
{
    /// <summary>All its doors, the main one, at <see cref="AccessCell"/>, first.</summary>
    public Doorway[] Doors => AllDoors ?? OpenCity.Sim.Doors.Only(Cell, Size, AccessCell);

    /// <summary>The main door.</summary>
    public Footing Door => Doors is [var main, ..] ? main.Foot : new(-1);
}

/// <summary>The buildings as they are at this very moment: some of this changes within the loops that ask for it.</summary>
public interface IBuildings
{
    /// <summary>One more than the highest number ever given out. Numbers below it may be free, and are given out again.</summary>
    int Count { get; }
    bool Exists(int id);
    Lot Lot(int id);
    byte Level(int id);
    int Occupants(int id);
    int Capacity(int id);
    bool Abandoned(int id);
    bool HasUtilities(int id);
}

/// <summary>One day at a workplace: staff due and arrived, and the game minutes their commutes took together.</summary>
public readonly record struct WorkDay(int Due, int Arrived, float CommuteSum, int CommuteCount)
{
    /// <summary>Share of those due who came; 1 when nobody was.</summary>
    public float Attendance => Due > 0 ? Math.Min(1f, Arrived / (float)Due) : 1f;
    /// <summary>Average commute in game minutes, 0 when there was none.</summary>
    public float Commute => CommuteCount > 0 ? CommuteSum / CommuteCount : 0;
}
