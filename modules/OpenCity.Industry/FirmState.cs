namespace OpenCity.Sim;

/// <summary>How the lorries of a firm get through.</summary>
public sealed class FirmState
{
    /// <summary>Industry: free-flow seconds its average lorry trip would take, and today's actual seconds and trips ended so far.</summary>
    public float FreightMean, FreightActualToday;
    public int FreightTripsToday;
    /// <summary>Industry: how much longer than on empty streets its lorries took over the last full day (1 = none went out).</summary>
    public float FreightRatio = 1f;
    /// <summary>Factories: how much of the next lorry load is packed, 1 = ready to go; below zero until it starts.</summary>
    public float Packed = -1f;
    /// <summary>Logistics: lorry loads from factories in the yard, on their way in and on their way out of town.</summary>
    public int Waiting, Arriving, Leaving;
    /// <summary>Logistics: restocking lorries sent to malls today, and how much longer than on empty streets the last one took.</summary>
    public int DeliveriesToday;
    public float LastDeliveryRatio = 1f;
    /// <summary>Logistics: the malls it delivered to today (not saved).</summary>
    public readonly HashSet<int> ServedMalls = [];
}
