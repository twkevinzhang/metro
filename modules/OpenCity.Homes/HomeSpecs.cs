namespace OpenCity.Sim;

/// <summary>The figures homes go by.</summary>
public static class HomeSpecs
{
    /// <summary>Open jobs that make a city of nobody as keen on homes as can be, and how many more it takes for each resident.</summary>
    public const float KeenJobs = 60f, KeenJobsPerResident = 0.15f;

    /// <summary>What a home without any commute would earn itself, and the minutes of commute that take 1 off it.</summary>
    public const float NoCommuteValue = 1.15f, CommuteMinutesPerValue = 60f;
    /// <summary>What a fully schooled home adds to that.</summary>
    public const float EducationValue = 0.1f;
    /// <summary>Residents who travel longer than this on average have had a bad day (game minutes).</summary>
    public const float BadCommuteMinutes = 75f;

    /// <summary>People a home of this level holds.</summary>
    public static int Capacity(int level, bool low) => low
        ? level switch { 1 => 8, 2 => 14, _ => 24 }
        : level switch { 1 => 8, 2 => 40, _ => 160 };
}
