namespace OpenCity.Sim;

/// <summary>The figures of a service point: where lorries hand over to handcarts at the edge of a walkway.</summary>
public static class ServiceSpecs
{
    public const int Cost = 4_000, Upkeep = 30;
    /// <summary>Lorry loads a day.</summary>
    public const int DailyLoads = 40;
    /// <summary>Garbage it holds until a truck comes for it.</summary>
    public const int GarbageRoom = 2_000;
    /// <summary>Cells along the walkway that a handcart goes.</summary>
    public const int Reach = 12;
    /// <summary>The minute of the day at which the garbage is brought in.</summary>
    public const int GarbageMinute = 6 * 60;
}

/// <summary>What is kept about a service point.</summary>
public sealed class ServiceState
{
    /// <summary>Loads ordered by way of it since midnight.</summary>
    public int LoadsToday;
}
