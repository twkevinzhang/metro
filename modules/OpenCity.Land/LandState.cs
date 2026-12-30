namespace OpenCity.Sim;

/// <summary>How a building fares on its land.</summary>
public sealed class LandState
{
    public byte Level = 1;
    public int BadDays;
    /// <summary>Days in a row on which it had all it needs to grow; -1 for a building that has not stood for a whole day yet.</summary>
    public int GoodDays = -1;
    public bool Abandoned;
    /// <summary>How many of the last nights in a row it stood derelict found that mended which drove everybody out.</summary>
    public int MendedDays;
    /// <summary>Why whoever is in it would have moved after the last full day, or None; what closed it, once it stands derelict.</summary>
    public ExitReason Exit;
    public float Attendance = 1f;
    /// <summary>Homes and industry: average commute of residents or staff over the last full day, in game minutes (0 = nobody commuted).</summary>
    public float CommuteYesterday;
}
