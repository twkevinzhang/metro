namespace OpenCity.Sim;

/// <summary>What a save keeps of a mall. Whatever is null was not kept at the time; lorries on their way never are.</summary>
/// <param name="Stock">Null in saves made before malls were supplied: such a mall loads full.</param>
/// <param name="Empty">Customers sent home empty-handed: today so far, yesterday.</param>
/// <param name="Loads">Lorries that arrived: from outside today, from parks today, from outside over the last 3 days, from parks over the last 3 days. Null when all zero.</param>
/// <param name="Recent">Customers on the last full days, newest first.</param>
/// <param name="Today">Customers by <see cref="ShopMode"/>, today so far; <paramref name="Yesterday"/> likewise.</param>
/// <param name="Outside">People from outside the map: how many are to come today, then those who came by <see cref="ShopMode"/>, today so far and yesterday. Null when there are none.</param>
/// <param name="OutsideMinutes">How long their way took at noon, null when there was none.</param>
/// <param name="AfterWork">How many of <paramref name="Outside"/> came from their work in the city, today so far and yesterday. Null when nobody did.</param>
/// <param name="Flown">How many are to fly in today, and who of <paramref name="Outside"/> did so far. Null when nobody does.</param>
/// <param name="FlightMinutes">How long the way from the airport took at noon, null when there was none.</param>
public sealed record SavedMall(int? Stock, int[]? Empty, int[]? Loads, int[] Recent, int[] Today, int[] Yesterday, bool OpenAllDay, int Grace, int WeakDays,
    int[]? Outside = null, float? OutsideMinutes = null, int[]? AfterWork = null, int[]? Flown = null, float? FlightMinutes = null);

/// <summary>The customers and shelves of a mall.</summary>
public sealed class MallState
{
    /// <summary>Days a mall that just opened, grew or shrank is left in peace.</summary>
    public const int GraceDays = 4;
    /// <summary>Full days that are remembered.</summary>
    public const int RecentDays = 3;

    /// <summary>Customers who came today so far, and those who set out for it today, still on their way included.</summary>
    public int CustomersToday, CustomersBound;
    /// <summary>Shares on the shelves; each customer takes one.</summary>
    public int Stock;
    /// <summary>Shares ordered and still on their way.</summary>
    public int OnTheWay;
    /// <summary>How much longer than on empty streets the last ordered lorry took; 1 until one has come. Not saved.</summary>
    public float LastLoadRatio = 1;
    /// <summary>Customers sent home empty-handed today.</summary>
    public int EmptyToday;
    /// <summary>Customers sent home empty-handed yesterday.</summary>
    public int EmptyYesterday;
    /// <summary>Lorries that arrived today from outside the map and from logistics parks, and the same for the last full days, newest first, three at most.</summary>
    public int OutsideLoadsToday, ParkLoadsToday;
    public int[] RecentOutsideLoads = [], RecentParkLoads = [];
    /// <summary>Today's and yesterday's customers by the way they came, indexed by <see cref="ShopMode"/>.</summary>
    public int[] ArrivedBy = new int[4], ArrivedByYesterday = new int[4];
    /// <summary>People from outside the map who are to come today; they are no part of the other counts but this and <see cref="RecentCustomers"/>.</summary>
    public int OutsidePlanned;
    /// <summary>Those of them who came and found something to buy, like <see cref="ArrivedBy"/>.</summary>
    public int[] OutsideBy = new int[4], OutsideByYesterday = new int[4];
    /// <summary>Those among them who work in the city and came by on their way home: who bought something today and yesterday, and who set out for it today.</summary>
    public int AfterWork, AfterWorkYesterday, AfterWorkBound;
    /// <summary>Game minutes the way from outside took when it was last looked at; endless when there was none.</summary>
    public float OutsideMinutes = float.PositiveInfinity;
    /// <summary>People who are to come today by way of the airport, on top of <see cref="OutsidePlanned"/>, and who of <see cref="OutsideBy"/> did.</summary>
    public int FlownPlanned, Flown;
    /// <summary>The same as <see cref="OutsideMinutes"/> from the airport.</summary>
    public float FlightMinutes = float.PositiveInfinity;
    /// <summary>Customers on each of the last full days it was open, newest first, three at most.</summary>
    public int[] RecentCustomers = [];
    /// <summary>It was already open at the last midnight, so today will count as a full day.</summary>
    public bool OpenAllDay;
    /// <summary>Full days it is still left in peace, and weak days in a row since.</summary>
    public int Grace = GraceDays, WeakDays;

    public SavedMall Capture()
    {
        int[] loads = [OutsideLoadsToday, ParkLoadsToday, .. Padded(RecentOutsideLoads), .. Padded(RecentParkLoads)];
        int[] outside = [OutsidePlanned, .. OutsideBy, .. OutsideByYesterday];
        return new(Stock, [EmptyToday, EmptyYesterday], loads.All(n => n == 0) ? null : loads,
            [.. RecentCustomers], [.. ArrivedBy], [.. ArrivedByYesterday], OpenAllDay, Grace, WeakDays,
            outside.All(n => n == 0) ? null : outside, float.IsFinite(OutsideMinutes) ? OutsideMinutes : null,
            AfterWork + AfterWorkYesterday == 0 ? null : [AfterWork, AfterWorkYesterday],
            FlownPlanned + Flown == 0 ? null : [FlownPlanned, Flown], float.IsFinite(FlightMinutes) ? FlightMinutes : null);

        static IEnumerable<int> Padded(int[] recent) => recent.Concat(Enumerable.Repeat(0, RecentDays)).Take(RecentDays);
    }

    /// <summary>Takes up where a save left off.</summary>
    /// <param name="level">The mall's level, which its shelves go by.</param>
    public void Restore(SavedMall d, int level)
    {
        RecentCustomers = [.. d.Recent.Take(RecentDays)];
        // those who walk were not always counted
        if (d.Today.Length is 3 or 4) ArrivedBy = [.. d.Today, .. new int[4 - d.Today.Length]];
        if (d.Yesterday.Length is 3 or 4) ArrivedByYesterday = [.. d.Yesterday, .. new int[4 - d.Yesterday.Length]];
        CustomersToday = CustomersBound = ArrivedBy.Sum();
        if (d.Outside is { Length: 9 } o) (OutsidePlanned, OutsideBy, OutsideByYesterday) = (Math.Max(0, o[0]), o[1..5], o[5..9]);
        OutsideMinutes = d.OutsideMinutes ?? float.PositiveInfinity;
        if (d.AfterWork is [var worked, var before]) (AfterWork, AfterWorkBound, AfterWorkYesterday) = (worked, worked, before);
        if (d.Flown is [var planned, var flown]) (FlownPlanned, Flown) = (Math.Max(0, planned), flown);
        FlightMinutes = d.FlightMinutes ?? float.PositiveInfinity;
        (OpenAllDay, Grace, WeakDays) = (d.OpenAllDay, d.Grace, d.WeakDays);
        if (d.Stock is { } stock) Stock = Math.Clamp(stock, 0, ShopSpecs.StockCap(level) * MarketSpecs.ShelfFactor);
        if (d.Empty is [var today, var yesterday]) (EmptyToday, EmptyYesterday) = (today, yesterday);
        if (d.Loads is { Length: 2 + 2 * RecentDays } l)
        {   // a day without a record loads as a day with no lorries
            (OutsideLoadsToday, ParkLoadsToday) = (l[0], l[1]);
            RecentOutsideLoads = [.. l[2..5]];
            RecentParkLoads = [.. l[5..8]];
        }
    }
}
