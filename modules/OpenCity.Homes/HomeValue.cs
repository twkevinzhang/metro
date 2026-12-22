namespace OpenCity.Sim;

/// <summary>What one day made of a home.</summary>
/// <param name="Earned">What that day alone made it worth, before any bounds; null when nobody commuted, and it stays worth what it was.</param>
/// <param name="Commute">Average commute in game minutes, 0 when there was none.</param>
/// <param name="Bad">Whether its residents travelled too long.</param>
public readonly record struct HomeDay(float? Earned, float Commute, bool Bad);

/// <summary>What a home is worth to those who live in it: a short commute above all.</summary>
public static class HomeValue
{
    /// <param name="commutes">Its residents' commutes; staff due and arrived are of no matter here.</param>
    /// <param name="servicePenalty">What a missing sewer and trash take off. It and the gap come off one after the other: added up first they would round differently.</param>
    /// <param name="serviceGap">What crime, fire risk and poor health take off.</param>
    /// <param name="education">Of its residents, 0..1.</param>
    public static HomeDay CloseDay(in WorkDay commutes, float servicePenalty, float serviceGap, float education)
    {
        if (commutes.CommuteCount <= 0) return default;
        var avg = commutes.CommuteSum / commutes.CommuteCount;
        var earned = HomeSpecs.NoCommuteValue - avg / HomeSpecs.CommuteMinutesPerValue - servicePenalty - serviceGap + HomeSpecs.EducationValue * education;
        return new(earned, avg, avg > HomeSpecs.BadCommuteMinutes);
    }
}
