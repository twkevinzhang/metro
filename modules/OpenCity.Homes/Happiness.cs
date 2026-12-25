namespace OpenCity.Sim;

/// <summary>What makes the people of a home happy, over one day.</summary>
/// <param name="Commute">Average commute in game minutes, 0 when nobody commutes.</param>
/// <param name="Utilities">Power and water both.</param>
public readonly record struct Wellbeing(float Commute, float Health, float Leisure, bool Utilities);

/// <summary>What a home keeps about its happiness.</summary>
public sealed class HappinessState
{
    /// <summary>0..1, as of the last midnight; below 0 when it has not been reckoned yet.</summary>
    public float Value = -1;
    /// <summary>How the people lived over the last full day.</summary>
    public Wellbeing Day;
    /// <summary>How the people lived on the last day before a protest; null while there is none, and in a home that is newer.</summary>
    public Wellbeing? Before;
}

/// <summary>How happy a home is, and when the whole city has had enough.</summary>
public static class Happiness
{
    public const float CommuteWeight = 0.5f, HealthWeight = 0.25f, LeisureWeight = 0.15f, UtilitiesWeight = 0.1f;
    /// <summary>Minutes of commuting that nobody minds, and that leave nothing of the good mood.</summary>
    public const float EasyCommute = 15, WorstCommute = 45;
    /// <summary>The city's average below which a protest begins, and at which it ends.</summary>
    public const float StartsBelow = 0.4f, EndsAt = 0.5f;
    /// <summary>A village does not take to the streets.</summary>
    public const int LeastPeople = 2_000;

    /// <summary>Full marks up to an easy commute, none from the worst on.</summary>
    public static float CommuteMark(float minutes) => Math.Clamp((WorstCommute - minutes) / (WorstCommute - EasyCommute), 0, 1);

    public static float Of(in Wellbeing home) =>
        CommuteWeight * CommuteMark(home.Commute) + HealthWeight * home.Health + LeisureWeight * home.Leisure + UtilitiesWeight * (home.Utilities ? 1 : 0);

    /// <summary>What counts during a protest: closing a road makes nobody unhappier, and whatever gets better is noticed. Power and water have nothing to do with roads.</summary>
    public static Wellbeing Better(in Wellbeing before, in Wellbeing now) =>
        new(Math.Min(before.Commute, now.Commute), Math.Max(before.Health, now.Health), Math.Max(before.Leisure, now.Leisure), now.Utilities);
}
