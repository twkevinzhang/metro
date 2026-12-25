namespace OpenCity.Sim;

/// <summary>From the first bad day to the day a building is given up, and from there to the day it is in use again. What makes a day a bad one is said in <see cref="MoveOut"/>.</summary>
public static class DerelictClock
{
    /// <summary>Counts bad days in a row.</summary>
    public static void CloseDay(LandState building, bool bad) => building.BadDays = bad ? building.BadDays + 1 : 0;

    /// <summary>Whether a building is given up tonight: whoever has wanted to move for long enough goes, whatever the reason.</summary>
    public static bool GivesUp(LandState building) => building.BadDays >= MoveOut.Days;

    /// <summary>It stands empty from now on, until things are mended or it is pulled down.</summary>
    public static void Abandon(LandState building) => building.Abandoned = true;

    /// <summary>One more night empty.</summary>
    /// <param name="mended">Whether what drove everybody out would do so no longer; see <see cref="MoveOut.Mended"/>.</param>
    public static void CloseEmptyDay(LandState building, bool mended)
    {
        building.EmptyDays++;
        building.MendedDays = mended ? building.MendedDays + 1 : 0;
    }

    /// <summary>Whether people move back in tonight.</summary>
    public static bool ComesBack(LandState building) => building.MendedDays >= MoveOut.DaysToReturn;

    /// <summary>Whether it is past saving: long empty, and nothing looking up.</summary>
    public static bool IsLost(LandState building) => building.EmptyDays >= MoveOut.DaysUntilLost && building.MendedDays == 0;

    /// <summary>In use again, as tall as it was and with a clean slate.</summary>
    public static void Reopen(LandState building)
    {
        building.Abandoned = false;
        building.Exit = ExitReason.None;
        (building.BadDays, building.GoodDays) = (0, -1);
        (building.EmptyDays, building.MendedDays) = (0, 0);
        (building.Attendance, building.CommuteYesterday) = (1, 0);
    }
}
