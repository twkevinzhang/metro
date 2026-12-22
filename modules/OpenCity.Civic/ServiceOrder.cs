namespace OpenCity.Sim;

/// <summary>What the public services want done outside their own books. Each is carried out before the call that gave it goes on.</summary>
public abstract record ServiceOrder
{
    private ServiceOrder() { }

    /// <summary>Puts a vehicle on the road. If it ends where it starts, its arrival is reported before this order returns.</summary>
    public sealed record Go(TripRequest Trip) : ServiceOrder;

    /// <summary>Takes vehicles off the road, all at once: taking them off one by one would leave the rest in another order.</summary>
    public sealed record Recall(IReadOnlySet<TripOwner> Owners) : ServiceOrder;

    /// <summary>A fire took this building: it has to go now, before anything else can happen at it.</summary>
    public sealed record BurnedDown(int Building) : ServiceOrder;
}
