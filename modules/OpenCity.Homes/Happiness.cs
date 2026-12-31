namespace OpenCity.Sim;

/// <summary>What makes the people of a home happy, over one day.</summary>
/// <param name="Commute">Average commute in game minutes, 0 when nobody commutes; see <see cref="Happiness.FeltCommute"/>.</param>
/// <param name="AtWork">Share of those who want to work that have a job.</param>
public readonly record struct Wellbeing(float Commute, float Health, float Leisure, float AtWork);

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
    public const float CommuteWeight = 0.4f, HealthWeight = 0.25f, LeisureWeight = 0.15f, WorkWeight = 0.2f;
    /// <summary>Minutes of commuting that nobody minds, and that leave nothing of the good mood.</summary>
    public const float EasyCommute = 15, WorstCommute = 45;
    /// <summary>With this share of the people out of work, nothing is left of the good mood either.</summary>
    public const float WorstJobless = 0.5f;
    /// <summary>The city's average below which a protest begins, and at which it ends.</summary>
    public const float StartsBelow = 0.6f, EndsAt = 0.7f;
    /// <summary>A home whose people are at least this happy grows to the last level wherever it stands, even where few people come by.</summary>
    public const float GrowsFrom = 0.9f;
    /// <summary>What living beside the central park adds, whatever else there is to be happy about.</summary>
    public const float FromCentralPark = 0.15f;
    /// <summary>With this share of the residents or of the staff without power or water, people protest however happy the city is on average.</summary>
    public const float TooManyCut = 1 / 3f;
    /// <summary>A village does not take to the streets.</summary>
    public const int LeastPeople = 2_000;

    /// <summary>Full marks up to an easy commute, none from the worst on.</summary>
    public static float CommuteMark(float minutes) => Math.Clamp((WorstCommute - minutes) / (WorstCommute - EasyCommute), 0, 1);

    /// <summary>Full marks when everybody who wants to work has a job.</summary>
    public static float WorkMark(float atWork) => Math.Clamp(1 - (1 - atWork) / WorstJobless, 0, 1);

    /// <summary>The average commute with those counted in whose workplace stood still without power or water: a day as bad as one they never got there.</summary>
    public static float FeltCommute(float minutes, int commutes, int idle) => idle > 0 ? (minutes * commutes + WorstCommute * idle) / (commutes + idle) : minutes;

    /// <param name="extra">See <see cref="FromCentralPark"/>.</param>
    public static float Of(in Wellbeing home, float extra) => Math.Min(1, Of(home) + extra);

    /// <summary>Whether people this happy make up for a quiet place. Goes by whole percent, the way the player reads it.</summary>
    /// <param name="needed">See <see cref="GrowsFrom"/>.</param>
    public static bool Grows(float happiness, float needed = GrowsFrom) => MathF.Floor(happiness * 100 + 0.001f) >= MathF.Round(needed * 100);

    public static float Of(in Wellbeing home) =>
        CommuteWeight * CommuteMark(home.Commute) + HealthWeight * home.Health + LeisureWeight * home.Leisure + WorkWeight * WorkMark(home.AtWork);

    /// <summary>What counts during a protest: closing a road makes nobody unhappier, and whatever gets better is noticed.</summary>
    public static Wellbeing Better(in Wellbeing before, in Wellbeing now) =>
        new(Math.Min(before.Commute, now.Commute), Math.Max(before.Health, now.Health), Math.Max(before.Leisure, now.Leisure), Math.Max(before.AtWork, now.AtWork));
}
