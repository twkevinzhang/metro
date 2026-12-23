namespace OpenCity.Sim;

/// <summary>Figures of how people move in, find work, go there and go shopping.</summary>
public static class ResidentSpecs
{
    // ---- moving in ----

    /// <summary>Share of newcomers who hold or seek a job.</summary>
    public const double WorkerShare = 0.55;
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
    /// <summary>Nobody is hired from outside while more than one in this many residents is out of work.</summary>
    public const int ResidentsPerJobless = 20;
    /// <summary>People from outside hired per city step at pace 1.</summary>
    public const int HiresPerStep = 40;
    /// <summary>People a line from outside brings to open jobs near its stations per city step, on top of those who come anyway.</summary>
    public const int HiresPerOutsideLine = 40;
    /// <summary>One in this many open places of a firm is filled from outside at a time; the rest wait for residents.</summary>
    public const int PlacesPerHire = 4;
    /// <summary>People from outside the city's firms can always win over, and the share of all jobs they can hold: without and with a metro line to the outside.</summary>
    public const int OutsidersAlways = 200;
    public const float OutsiderShare = 0.5f, OutsiderShareByMetro = 0.7f;

    // ---- shopping ----

    /// <summary>Those without a job go before the afternoon rush, which is when the trains have room.</summary>
    public const int HomebodyToMinute = 960;
    /// <summary>Those with a job go once they have been home this long. Whoever is late, or still out at another mall, tries again this often.</summary>
    public const int RestMinutes = 60, RetryMinutes = 30;
    /// <summary>How often a day somebody without and with a job goes to a mall next door: about three in ten of the whole city. The further away, the less often; each mall for itself.</summary>
    public const double HomebodyShopRate = 0.45, WorkerShopRate = 0.18;
    public const int ShopStayMinutes = 30;
}
