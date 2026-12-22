namespace OpenCity.Sim;

/// <summary>Figures that more than one module goes by.</summary>
public static class Shared
{
    /// <summary>A commute that took longer than this has failed (game minutes).</summary>
    public const float CommuteFailMinutes = 90f;
    /// <summary>Speed lorries would make on an empty two-lane street, in metres per second.</summary>
    public const float FreeFlowSpeed = 11f;
    /// <summary>Lorry trips that keep every firm away, as a multiple of the time they take on empty streets.</summary>
    public const float FreightAwful = 4f;
    /// <summary>How much faster than its speed limit a road with a bus lane counts when a bus picks its route.</summary>
    public const float BusLaneBoost = 1.3f;
    /// <summary>People go out to shop between these minutes of the day.</summary>
    public const int ShopFromMinute = 600, ShopToMinute = 1200;
}
