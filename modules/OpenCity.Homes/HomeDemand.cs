namespace OpenCity.Sim;

/// <summary>What work there is, and for whom.</summary>
/// <param name="Vacant">Jobs in the city that nobody has and that ask for no schooling: those who move in have none. Below zero when workplaces hold more staff than they have room for.</param>
/// <param name="External">Staff who live outside: they would rather live here.</param>
/// <param name="OutsideLeft">Jobs beyond the map that residents could still take.</param>
public readonly record struct JobMarket(int Vacant, int External, int OutsideLeft, int Unemployed, int Population);

/// <summary>How much people want to move to the city: they come for jobs.</summary>
public static class HomeDemand
{
    /// <summary>-1..1.</summary>
    public static float Of(in JobMarket jobs) => Math.Clamp(Uncapped(jobs), -1, 1);

    /// <summary>The same before it is capped, to tell what moves it.</summary>
    public static float Uncapped(in JobMarket jobs) =>
        (jobs.Vacant + jobs.External + jobs.OutsideLeft - jobs.Unemployed) / (HomeSpecs.KeenJobs + jobs.Population * HomeSpecs.KeenJobsPerResident);
}
