namespace OpenCity.Sim;

/// <summary>What the garbage service wants done on the roads. Each order is carried out before the call that gave it goes on.</summary>
public abstract record GarbageOrder
{
    private GarbageOrder() { }

    /// <summary>Puts a truck on the road. If it ends where it starts, its arrival is reported before this order returns.</summary>
    public sealed record Go(TripRequest Trip) : GarbageOrder;

    /// <summary>Takes trucks off the road, all at once: taking them off one by one would leave the rest of the traffic in another order.</summary>
    public sealed record Recall(IReadOnlySet<TripOwner> Owners) : GarbageOrder;
}
