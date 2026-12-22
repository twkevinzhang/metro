namespace OpenCity.Sim;

/// <summary>From the first bad day to the wrecking ball: how long buildings hold out, and how long they stand empty.</summary>
public static class DerelictClock
{
    /// <summary>Whether a workplace had a bad day of its own; one without power or water has had one in any case.</summary>
    public static bool BadDayAtWork(LandState building, int occupants) =>
        building.Exit != ExitReason.None || occupants > 0 && building.Attendance < LandSpecs.BadAttendance;

    /// <summary>Counts bad days in a row.</summary>
    public static void CloseDay(LandState building, bool bad) => building.BadDays = bad ? building.BadDays + 1 : 0;

    /// <summary>
    /// Whether a building is given up tonight. No water or power, or too much tax: they go at once. Bad traffic drives them out a few at a time,
    /// and each one that goes leaves the road a little emptier for the rest.
    /// </summary>
    /// <param name="rng">Rolled only for a building that has had enough of the traffic.</param>
    public static bool GivesUp(LandState building, bool hasUtilities, Random rng)
    {
        var jammed = hasUtilities && building.Exit != ExitReason.Tax;
        return building.BadDays >= LandSpecs.ExitDays && (!jammed || rng.NextDouble() < LandSpecs.JamExitChance);
    }

    public static void Abandon(LandState building)
    {
        building.Abandoned = true;
        building.AbandonedDays = 0;
    }

    /// <summary>Another day has gone by over a derelict building; true once it has to come down.</summary>
    public static bool Decay(LandState building) => ++building.AbandonedDays >= LandSpecs.DerelictDays;
}
