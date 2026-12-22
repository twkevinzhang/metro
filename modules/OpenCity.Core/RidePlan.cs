namespace OpenCity.Sim;

/// <summary>
/// A way to ride from one place to another: the stops and stations to get on and off at, in order; -1 where that part is
/// not needed. Whoever chooses between rides goes by their seconds and hands the plan back as it is.
/// </summary>
public readonly record struct RidePlan(int BusIn1, int BusIn2, int Station1, int Station2, int BusOut1, int BusOut2)
{
    /// <summary>Stands for the far end of a trip to or from outside where a ride asks for a cell.</summary>
    public const int OffMap = -2;

    public static RidePlan ByBus(int from, int to) => new(from, to, -1, -1, -1, -1);
    public static RidePlan ByMetro(int from, int to) => new(-1, -1, from, to, -1, -1);
}
