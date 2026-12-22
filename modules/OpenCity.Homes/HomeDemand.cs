namespace OpenCity.Sim;

/// <summary>What work there is, and for whom.</summary>
/// <param name="Vacant">Jobs in the city that nobody has. Below zero when workplaces hold more staff than they have room for.</param>
/// <param name="External">Staff who live outside: they would rather live here.</param>
/// <param name="OutsideLeft">Jobs beyond the map that residents could still take.</param>
public readonly record struct JobMarket(int Vacant, int External, int OutsideLeft, int Unemployed, int Population);

/// <summary>How much people want to move to the city: they come for jobs.</summary>
public static class HomeDemand
{
    /// <summary>-1..1 for the jobs alone; taxes come off after that.</summary>
    /// <param name="taxPressure">What the tax on homes takes off demand; less than nothing when it is low.</param>
    public static float Of(in JobMarket jobs, float taxPressure) =>
        Math.Clamp((jobs.Vacant + jobs.External + jobs.OutsideLeft - jobs.Unemployed) / (HomeSpecs.KeenJobs + jobs.Population * HomeSpecs.KeenJobsPerResident), -1, 1) - taxPressure;
}
