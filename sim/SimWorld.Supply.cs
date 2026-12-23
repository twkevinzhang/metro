using System.Runtime.InteropServices;

namespace OpenCity.Sim;

/// <summary>Finds out where malls could get their goods from, sends the lorries that <see cref="Restocking"/> orders, and tells the parks how theirs did.</summary>
public sealed partial class SimWorld
{
    private readonly Restocking _restocking;
    private readonly List<Offer> _parkOffers = [];

    public int DeliveriesOut => _restocking.Out.Count;

    /// <summary>For tests: the restocking lorries on the road, by the id of their trip.</summary>
    internal IReadOnlyCollection<int> DeliveryIds => _restocking.Out;

    /// <inheritdoc cref="Restocking.GateRatios"/>
    public IReadOnlyCollection<float> GateRatios => _restocking.GateRatios;

    private void RestockMalls()
    {
        // one after the other, each with fresh offers: a lorry that has just left makes the next one wait longer at the gate
        foreach (var b in Buildings)
            if (b is { IsMall: true } mall && _restocking.IsDue(mall.Id)) Restock(mall);
    }

    private void Restock(Building mall)
    {
        // the gate first, then every park in the order of the buildings: looking up a drive settles it until the next refresh
        var gate = GateFor(mall.AccessCell, mall.Id, inbound: true);
        var outside = Offer.FromOutside(gate, gate >= 0 ? Traffic.Paths.TravelSeconds(gate, mall.AccessCell) + GateWait(gate) : float.PositiveInfinity);
        _parkOffers.Clear();
        foreach (var p in Buildings)
        {
            if (p is not { Industry: IndustryKind.Logistics } || !ShopRules.IsOpen(View, p.Id) || !_freight.CanServe(p.Id)) continue;
            _parkOffers.Add(new(p.Id, p.Seed, p.AccessCell, Traffic.Paths.TravelSeconds(p.AccessCell, mall.AccessCell) * p.LastDeliveryRatio));
        }
        if (_restocking.Order(mall.Id, outside, CollectionsMarshal.AsSpan(_parkOffers)) is not { } load) return;
        if (load.Park >= 0)
        {
            var park = Buildings[load.Park]!;
            park.DeliveriesToday++;
            NoteFreightSent(park, load.Free);
            _freight.Lend(park.Id, load.Trip.Owner.Id);
        }
        Dispatch(load.Trip);
    }

    private void OnDeliveryArrive(int id, bool failed, float travel)
    {
        var done = _restocking.Finish(id, failed, travel);
        // one that was called off has already driven home, its load still on board
        _freight.Returned(id, done?.Seconds ?? 0, delivered: done is { Failed: false });
        if (done is not { } trip) return;
        // the park may be gone, or its number reused by another building: then nobody is scored
        if (Buildings.ElementAtOrDefault(trip.Park) is not { Industry: IndustryKind.Logistics } park || park.Seed != trip.Seed) return;
        NoteFreightDone(park, trip.Failed, trip.Seconds);
        park.LastDeliveryRatio = trip.Ratio;
        if (!trip.Failed) park.ServedMalls.Add(trip.Mall);
    }

    /// <summary>The lorries bound for a mall that is gone or closed turn round for where they came from.</summary>
    private void VoidDeliveries(int mallId)
    {
        var loads = _restocking.Cancel(mallId);
        if (loads.Count == 0) return;
        Traffic.Redirect(loads.Select(l => l.Dest).Distinct().ToArray(),
            loads.ToDictionary(l => l.Lorry, l => l.Park < 0 ? Traffic.NearestGate : Buildings.ElementAtOrDefault(l.Park)?.AccessCell ?? -1));
    }
}
