namespace OpenCity.Sim;

/// <summary>From the first bad day to the day a building is given up. What makes a day a bad one is said in <see cref="MoveOut"/>.</summary>
public static class DerelictClock
{
    /// <summary>Counts bad days in a row.</summary>
    public static void CloseDay(LandState building, bool bad) => building.BadDays = bad ? building.BadDays + 1 : 0;

    /// <summary>Whether a building is given up tonight: whoever has wanted to move for long enough goes, whatever the reason.</summary>
    public static bool GivesUp(LandState building) => building.BadDays >= MoveOut.Days;

    /// <summary>It stands empty from now on, until the player has it pulled down.</summary>
    public static void Abandon(LandState building) => building.Abandoned = true;
}
