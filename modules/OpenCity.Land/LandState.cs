namespace OpenCity.Sim;

/// <summary>What the land under a building is worth, and how the building fares on it.</summary>
public sealed class LandState
{
    public byte Level = 1;
    public float LandValue = 0.7f;
    /// <summary>The part of <see cref="LandValue"/> the building earns itself by its commute and services; the rest comes from its surroundings.</summary>
    public float OwnValue = 0.7f;
    public int BadDays;
    public int AbandonedDays;
    public bool Abandoned;
    /// <summary>Industry: what made the last full day a bad one, or None.</summary>
    public ExitReason Exit;
    public float Attendance = 1f;
    /// <summary>Homes and industry: average commute of residents or staff over the last full day, in game minutes (0 = nobody commuted).</summary>
    public float CommuteYesterday;
}
