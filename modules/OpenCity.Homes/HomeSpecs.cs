namespace OpenCity.Sim;

/// <summary>The figures homes go by.</summary>
public static class HomeSpecs
{
    /// <summary>Open jobs that make a city of nobody as keen on homes as can be, and how many more it takes for each resident.</summary>
    public const float KeenJobs = 60f, KeenJobsPerResident = 0.15f;

    /// <summary>People a home of this level holds.</summary>
    public static int Capacity(int level) => level switch { 1 => 8, 2 => 40, _ => 160 };
}
