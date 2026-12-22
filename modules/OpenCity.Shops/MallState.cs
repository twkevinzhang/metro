namespace OpenCity.Sim;

/// <summary>The customers and shelves of a mall.</summary>
public sealed class MallState
{
    /// <summary>Days a mall that just opened, grew or shrank is left in peace.</summary>
    public const int GraceDays = 4;

    /// <summary>Customers who came today so far, and those who set out for it today, still on their way included.</summary>
    public int CustomersToday, CustomersBound;
    /// <summary>Shares on the shelves; each customer takes one.</summary>
    public int Stock;
    /// <summary>Shares ordered and still on their way.</summary>
    public int OnTheWay;
    /// <summary>Customers sent home empty-handed today.</summary>
    public int EmptyToday;
    /// <summary>Customers sent home empty-handed yesterday.</summary>
    public int EmptyYesterday;
    /// <summary>Lorries that arrived today from outside the map and from logistics parks, and the same for the last full days, newest first, three at most.</summary>
    public int OutsideLoadsToday, ParkLoadsToday;
    public int[] RecentOutsideLoads = [], RecentParkLoads = [];
    /// <summary>Today's and yesterday's customers by the way they came, indexed by <see cref="ShopMode"/>.</summary>
    public int[] ArrivedBy = new int[3], ArrivedByYesterday = new int[3];
    /// <summary>Customers on each of the last full days it was open, newest first, three at most.</summary>
    public int[] RecentCustomers = [];
    /// <summary>It was already open at the last midnight, so today will count as a full day.</summary>
    public bool OpenAllDay;
    /// <summary>Full days it is still left in peace, and weak days in a row since.</summary>
    public int Grace = GraceDays, WeakDays;
}
