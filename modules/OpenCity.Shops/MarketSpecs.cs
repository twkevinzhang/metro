namespace OpenCity.Sim;

/// <summary>The figures the night market and the wholesale market go by. Minutes are those of the day.</summary>
public static class MarketSpecs
{
    // ---- the night market ----

    /// <summary>It opens and closes, and the last guests get in, at these minutes.</summary>
    public const int NightFrom = 18 * 60, NightTo = 24 * 60, NightLastEntry = 23 * 60;
    /// <summary>People it has room for in one night, and what each of them brings the city.</summary>
    public const int NightGuests = 3_000, PerGuest = 3;

    // ---- the wholesale market ----

    /// <summary>Shares on one of its lorries, which is what a logistics park's holds too, and how many times that a lorry from outside brings.</summary>
    public const int LoadSize = 75, LoadsFromOutside = 4;
    /// <summary>The goods are sent for from then on, so that the first get there at three; by the second of these all of them should have been, and after the last nothing more is.</summary>
    public const int BuysFrom = 2 * 60 + 45, BoughtBy = 4 * 60 + 30, BuysTo = 5 * 60;
    /// <summary>Its lorries set out for the malls from then on, and what gets there before the second is paid for.</summary>
    public const int SendsFrom = 3 * 60 + 30, PaidUntil = 6 * 60;
    /// <summary>Lorries it runs, minutes it takes to load one, and how many leave the yard in a minute.</summary>
    public const int Lorries = 60, LoadMinutes = 10, LeavePerMinute = 6;
    /// <summary>What a share that got to a mall in time brings the city, in cents.</summary>
    public const int CentsPerShare = 50;
    /// <summary>With it, malls have shelves for so many times the usual.</summary>
    public const int ShelfFactor = 2;
    /// <summary>Logistics parks keep goods back for it from the evening until it stops buying: so much of the room in their yard.</summary>
    public const int KeptFrom = 18 * 60;
    public const float KeptShare = 0.5f;
}
