namespace OpenCity.Sim;

/// <summary>The figures garbage collection goes by.</summary>
public static class GarbageSpecs
{
    public const int DumpDailyCapacity = 12_000;
    public const int DumpTrucks = 10;
    public const int TruckCapacity = 200;
    /// <summary>Days without a truck until bags pile up on the curb.</summary>
    public const int TrashDays = 3;
    /// <summary>A building's bins hold what it makes in this many days; what is beyond that is not counted.</summary>
    public const int BinDays = 5;
    /// <summary>Less than this is not worth a stop, unless bags are on the curb already.</summary>
    public const int WorthAStop = 10;
    /// <summary>A truck goes back once it is this full, has made this many stops or finds nothing more within this many cells.</summary>
    public const float FullEnough = 0.9f;
    public const int MaxStops = 12, NextStopCells = 8;
    /// <summary>Dumps look for work this often.</summary>
    public const int DispatchMinutes = 30;
}
