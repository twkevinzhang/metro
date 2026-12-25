namespace OpenCity.Sim;

/// <summary>What the land under a building is worth, and how the building fares on it.</summary>
public sealed class LandState
{
    public byte Level = 1;
    public float LandValue = 0.7f;
    /// <summary>The part of <see cref="LandValue"/> the building earns itself by its commute and services; the rest comes from its surroundings.</summary>
    public float OwnValue = 0.7f;
    public int BadDays;
    /// <summary>Days in a row on which it had all it needs to grow; -1 for a building that has not stood for a whole day yet.</summary>
    public int GoodDays = -1;
    public bool Abandoned;
    /// <summary>Nights it has stood derelict, and how many of the last ones in a row found that mended which drove everybody out.</summary>
    public int EmptyDays, MendedDays;
    /// <summary>Why whoever is in it would have moved after the last full day, or None; what closed it, once it stands derelict.</summary>
    public ExitReason Exit;
    public float Attendance = 1f;
    /// <summary>Homes and industry: average commute of residents or staff over the last full day, in game minutes (0 = nobody commuted).</summary>
    public float CommuteYesterday;
}
