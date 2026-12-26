namespace OpenCity.Sim;

/// <summary>Figures that more than one module goes by.</summary>
public static class Shared
{
    /// <summary>A commute that took longer than this has failed (game minutes).</summary>
    public const float CommuteFailMinutes = 45f;
    /// <summary>Speed lorries would make on an empty two-lane street, in metres per second.</summary>
    public const float FreeFlowSpeed = 11f;
    /// <summary>Lorry trips that keep every firm away and make those there want to move, as a multiple of the time they take on empty streets.</summary>
    public const float FreightAwful = 3f;
    /// <summary>How much faster than its speed limit a road with a bus lane counts when a bus picks its route.</summary>
    public const float BusLaneBoost = 1.3f;
    /// <summary>Physics seconds a vehicle is seen on the road beyond the edge of the map, driving up to a gate or away from it.</summary>
    public const float ApproachSeconds = 40f;
    /// <summary>People go out to shop between these minutes of the day.</summary>
    public const int ShopFromMinute = 600, ShopToMinute = 1320;
    /// <summary>The least schooling a kind of industry takes its staff with; shops and the rest take anybody.</summary>
    public static Schooling SchoolingNeeded(IndustryKind k) => k switch
    {
        IndustryKind.Electronics => Schooling.HighSchool,
        IndustryKind.Headquarters => Schooling.University,
        _ => Schooling.None,
    };
    /// <summary>The share of residents who work.</summary>
    public const double WorkerShare = 0.55;
    /// <summary>How often a day somebody without and with a job goes shopping when there is one mall, next door. More malls add up, to once a day at most.</summary>
    public const double HomebodyShopRate = 0.45, WorkerShopRate = 0.18;
}
