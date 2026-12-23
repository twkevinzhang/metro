namespace OpenCity.Sim;

/// <summary>Who lives or works in a building, and how they got to work today.</summary>
public sealed class StaffState
{
    public int Occupants;
    /// <summary>Homes: share of those who work that is off sick on a day, 0..1.</summary>
    public float SickShare;
    public int ArrivalsToday;
    /// <summary>Staff whose working day began today, whether or not they could set out.</summary>
    public int DueToday;
    public float CommuteSumToday;
    public int CommuteCountToday;
}
