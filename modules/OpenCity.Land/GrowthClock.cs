namespace OpenCity.Sim;

/// <summary>From the first good day to the next level: buildings grow by the same nightly books they are given up by (<see cref="DerelictClock"/>).</summary>
public static class GrowthClock
{
    /// <summary>Counts good days in a row. A building put up today has not had a whole day yet: tonight only makes it one that has.</summary>
    public static void CloseDay(LandState building, bool good) => building.GoodDays = building.GoodDays < 0 ? 0 : good ? building.GoodDays + 1 : 0;

    /// <summary>Whether a building goes up a level tonight.</summary>
    /// <param name="commute">How good the commute of its people is, 0..1.</param>
    /// <param name="rng">Rolled only for a building with enough good days behind it.</param>
    public static bool Grows(LandState building, float commute, Random rng) =>
        building.GoodDays >= LandSpecs.GoodDaysToGrow(building.Level) && rng.NextDouble() < UpgradeRules.Chance(building, commute);

    /// <summary>Good days still to come before it may grow, tonight included; 0 once any night may be the one.</summary>
    public static int DaysToGo(LandState building) => building.GoodDays < 0 ? LandSpecs.GoodDaysToGrow(building.Level) + 1 : Math.Max(0, LandSpecs.GoodDaysToGrow(building.Level) - building.GoodDays);

    /// <summary>Up a level: the days start over.</summary>
    public static void Grew(LandState building)
    {
        building.Level++;
        building.GoodDays = 0;
    }
}
