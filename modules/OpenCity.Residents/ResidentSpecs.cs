namespace OpenCity.Sim;

/// <summary>Figures of how people move in, find work, go there and go shopping.</summary>
public static class ResidentSpecs
{
    /// <summary>Cells people walk to work at most.</summary>
    public const int WalkCells = 8;
    // ---- moving in ----

    /// <summary>City steps in which an empty home would fill up, if the city grew at pace 1.</summary>
    public const int StepsToFillAHome = 6;

    // ---- the working day ----

    /// <summary>People set out for work and for home between these minutes of the day, both included.</summary>
    public const int WorkFrom = 390, WorkTo = 510, HomeFrom = 990, HomeTo = 1110;
    /// <summary>Headquarters staff all set out within this half hour (minutes of the day).</summary>
    public const int HeadquartersWorkFrom = 510, HeadquartersWorkTo = 540;
    /// <summary>Workdays in a row somebody does not get there, or far too late, before giving up the job.</summary>
    public const int FailsToQuit = 3;
    /// <summary>Midnights without a job before somebody leaves the city.</summary>
    public const int JoblessDays = 5;
    /// <summary>How much of a bad drive is still remembered after each commute made some other way: half of it after a week.</summary>
    public const float DriveMemory = 0.95f;

    // ---- finding work ----

    /// <summary>Jobs beyond the map that residents can commute to, once the city has none left.</summary>
    public const int OutsideJobs = 200;
    /// <summary>Whoever has a job looks for one that costs less to get to, in time and money, on one day in this many, and takes it if that is at least this many times less.</summary>
    public const int DaysBetweenLooks = 7, TimesQuickerToMove = 2;
    /// <summary>Whoever took longer than this to get to work (game minutes) looks for a quicker way to work without waiting for that day.</summary>
    public const float LongCommute = 20;
    /// <summary>Whoever got to work by train or bus within this many game minutes does not look at all.</summary>
    public const float ContentRide = 30;
    /// <summary>Firms somebody weighs up: so many of the nearest, and so many of those a ride takes them to.</summary>
    public const int NearFirmsWeighed = 5, RideFirmsWeighed = 5;
    /// <summary>Once the ways to so many firms have been looked up in a city step, whoever else looks around does so in the next: all at once would be a hitch in a large city.</summary>
    public const int FirmsLookedUpPerStep = 60;
    /// <summary>Nobody is hired from outside while more than one in this many residents is out of work.</summary>
    public const int ResidentsPerJobless = 20;
    /// <summary>People from outside hired per city step at pace 1.</summary>
    public const int HiresPerStep = 40;
    /// <summary>People from outside go by what the way to a firm was like at most so many game minutes ago; no more than so many are looked up per city step, as each takes a search of the whole road network.</summary>
    public const int OutsideWayMinutes = 60, OutsideWaysPerStep = 30;
    /// <summary>One in this many open places of a firm is filled from outside at a time, and one at least, or a small firm would never be full; the rest wait for residents.</summary>
    public const int PlacesPerHire = 4;
    /// <summary>People from outside the city's firms can always win over, and the share of all jobs they can hold: as it is, and with a metro line to the outside or an elevated road that leads from the highway into town.</summary>
    public const int OutsidersAlways = 200;
    public const float OutsiderShare = 0.5f, OutsiderShareWideOpen = 0.7f;

    // ---- shopping ----

    /// <summary>
    /// How busy the shops are in each hour they are open, Monday to Sunday: people who left the gates at Zhongxiao Fuxing station in Taipei, on the average day of November 2026.
    /// Source: Taipei Metro, hourly origin-destination counts (data.gov.tw/dataset/128506). Only the shape of a day counts, not how many people it adds up to.
    /// </summary>
    public static readonly int[][] ShopHours =
    [
        [3167, 3294, 3322, 3079, 2734, 2631, 3000, 3837, 4777, 2697, 1478, 1016],
        [3128, 3138, 3230, 2907, 2549, 2472, 2944, 3827, 4834, 2602, 1421, 1042],
        [3162, 3288, 3307, 3050, 2669, 2594, 3060, 4023, 5066, 2730, 1460, 1125],
        [3494, 3761, 3548, 3321, 2864, 2751, 3309, 4211, 5475, 2926, 1519, 1165],
        [3497, 3837, 3838, 3581, 3312, 3166, 3779, 5318, 6980, 3785, 1982, 1513],
        [4016, 4933, 4634, 4752, 4788, 4712, 4725, 4960, 4001, 2608, 1802, 1410],
        [3162, 4263, 4004, 4437, 4828, 4617, 4471, 4089, 3073, 2035, 1389, 1002],
    ];
    /// <summary>Those without a job go before this minute; the evening is left to those who come home from work.</summary>
    public const int HomebodyToMinute = 1050;
    /// <summary>Those with a job go once they have been home this long. Whoever is late tries again this often.</summary>
    public const int RestMinutes = 60, RetryMinutes = 30;
    public const int ShopStayMinutes = 30;

    // ---- the night market ----

    /// <summary>People set out for it between these minutes of the day, those with a job once they have been home for a while, and stay this long: whoever gets there within the longest trip there is still gets in, and is out again by midnight.</summary>
    public const int NightFromMinute = 1080, NightToMinute = 1335, NightStayMinutes = 60;
    /// <summary>Everybody goes one night in so many.</summary>
    public const int NightTurnDays = 7;

    // ---- outings ----

    /// <summary>From this day of the week on people go on an outing: half of them on the first of the two days, the rest on the second.</summary>
    public const int WeekendFrom = 5;
    /// <summary>They set out between these minutes, as busy by the hour as the shops are, and stay this long.</summary>
    public const int OutingFromMinute = 600, OutingToMinute = 1200, ParkStayMinutes = 60;

    // ---- school ----

    /// <summary>Days a stage of school takes.</summary>
    public static int StudyDays(Schooling stage) => stage switch { Schooling.Elementary => 3, Schooling.HighSchool => 4, _ => 6 };
    /// <summary>What somebody's schooling adds to the education of their home, 0..1.</summary>
    public static float SchoolingValue(Schooling s) => s switch { Schooling.Elementary => 0.4f, Schooling.HighSchool => 0.75f, Schooling.University => 1f, _ => 0f };
}
