namespace OpenCity.Sim;

/// <summary>The firms' own lorries setting out.</summary>
public sealed partial class SimWorld
{
    private void SendFreight()
    {
        foreach (var b in Buildings)
        {
            if (b is not { Zone: ZoneType.Industrial, Abandoned: false } || b.Occupants == 0 || b.AccessCell < 0) continue;
            // a park's own fleet runs to the highway whether or not malls order from it; their restocking comes on top
            if (Rng.NextDouble() > IndustrySpecs.FreightRate(b.Industry) * b.Level * Tuning.Pace(b.Industry) || LorriesOut(b.Id) >= Tuning.Lorries(b.Industry, b.Level)) continue;
            var dest = b.Industry != IndustryKind.Logistics && NearestPark(b.AccessCell) is >= 0 and var park ? Buildings[park]!.AccessCell
                // a firm that cannot reach any gate still tries, and the failed delivery counts against its site
                : GateFor(b.AccessCell, b.Id, inbound: false) is >= 0 and var gate ? gate : _gates.Count > 0 ? _gates[0] : -1;
            if (dest < 0) continue;
            FreightDestinations.Add(dest);
            SendLorry(b, dest);
        }
    }

    /// <summary>For tests: where each of this step's freight lorries was sent.</summary>
    internal List<int> FreightDestinations { get; } = [];
}
