namespace OpenCity.Sim;

/// <summary>What the city can hold: each brings people in, and money with those who get there.</summary>
public enum EventKind : byte { Election, Sports, Concert }

/// <summary>How many are asked to come. An election has no size: it goes by who lives in the city.</summary>
public enum EventSize : byte { Small, Medium, Large }

/// <summary>The figures events go by.</summary>
public static class EventSpecs
{
    public const int Kinds = 3;
    /// <summary>An event is booked at least this many days ahead, and at most so many.</summary>
    public const int BookFromDays = 2, BookToDays = 14;
    /// <summary>Days between two events of the same kind.</summary>
    public const int CooldownDays = 7;
    /// <summary>Minutes it takes everybody to leave once the event is over.</summary>
    public const int LeaveMinutes = 30;
    /// <summary>Events whose figures are kept for the player to look back on.</summary>
    public const int RecentEvents = 10;
    /// <summary>Share of the residents who go and vote, and the minutes that takes each of them.</summary>
    public const float ElectionTurnout = 0.6f;
    public const int ElectionStayMinutes = 15;

    /// <summary>People who are asked to come; 0 for an election, which goes by the city.</summary>
    public static int Audience(EventKind k, EventSize s) => (k, s) switch
    {
        (EventKind.Concert, EventSize.Small) => 2_000,
        (EventKind.Concert, EventSize.Medium) => 6_000,
        (EventKind.Concert, _) => 15_000,
        (EventKind.Sports, EventSize.Small) => 1_500,
        (EventKind.Sports, EventSize.Medium) => 4_000,
        (EventKind.Sports, _) => 10_000,
        _ => 0,
    };

    /// <summary>What it costs to hold, paid when it is booked.</summary>
    public static long Fee(EventKind k, EventSize s) => (k, s) switch
    {
        (EventKind.Concert, EventSize.Small) => 15_000,
        (EventKind.Concert, EventSize.Medium) => 45_000,
        (EventKind.Concert, _) => 100_000,
        (EventKind.Sports, EventSize.Small) => 8_000,
        (EventKind.Sports, EventSize.Medium) => 20_000,
        (EventKind.Sports, _) => 50_000,
        _ => 2_000,
    };

    /// <summary>What everybody who gets in brings the city.</summary>
    public static int PerHead(EventKind k) => k switch { EventKind.Concert => 20, EventKind.Sports => 12, _ => 2 };

    /// <summary>Share of the audience that comes from outside the map.</summary>
    public static float OutsiderShare(EventKind k) => k switch { EventKind.Concert => 0.8f, EventKind.Sports => 0.5f, _ => 0 };

    /// <summary>Minutes of the day between which people are let in.</summary>
    public static (int From, int To) Doors(EventKind k) => k switch { EventKind.Concert => (17 * 60, 19 * 60), EventKind.Sports => (12 * 60, 14 * 60), _ => (8 * 60, 16 * 60) };

    /// <summary>The minute of the day it is over and everybody starts for home; an election is over when the doors close.</summary>
    public static int EndsAt(EventKind k) => k switch { EventKind.Concert => 22 * 60, EventKind.Sports => 17 * 60, _ => Doors(k).To };

    /// <summary>The kind of building it is held at; an election at every one of them.</summary>
    public static BuildingKind Venue(EventKind k) => k switch { EventKind.Concert => BuildingKind.AmusementPark, EventKind.Sports => BuildingKind.SportsPark, _ => BuildingKind.ElementarySchool };

    /// <summary>Whether a day of the calendar is a Saturday or Sunday; a city starts on a Monday.</summary>
    public static bool IsWeekend(int day) => day % 7 >= 5;
}
