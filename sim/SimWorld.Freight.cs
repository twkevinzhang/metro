namespace OpenCity.Sim;

/// <summary>The firms' own lorries setting out; <see cref="FreightDesk"/> keeps track of them.</summary>
public sealed partial class SimWorld
{
    private readonly FreightDesk _freight;

    internal int LorriesOut(int firm) => _freight.LorriesOut(firm);

    /// <summary>Lorries a firm has, and how many of them are out, on their way back or loading.</summary>
    public (int Busy, int All) FleetOf(Building firm)
    {
        var all = Tuning.Lorries(firm.Industry, firm.Level);
        return (all - Math.Min(all, _freight.FreeLorries(firm.Id)), all);
    }

    private void SendFreight()
    {
        // a park keeps a load back for the malls, who would otherwise find it empty and send for one from outside
        var keep = Buildings.Any(m => m is { IsMall: true } && ShopRules.IsOpen(View, m.Id)) ? FirmSpecs.LoadsKeptForMalls : 0;
        foreach (var b in Buildings)
        {
            if (b is null) continue;
            _freight.Pack(b.Id);
            while (_freight.IsDue(b.Id, keep))
            {
                // asked one after the other, each only if it comes to that: looking up a drive settles it until the next refresh
                var park = _freight.ParkFor(b.Id);
                var dest = park >= 0 ? Buildings[park]!.AccessCell : GateFor(b.AccessCell, b.Id, inbound: false);
                // a firm that cannot reach any gate still tries, and the failed delivery counts against its site
                if (dest < 0 && Gates.Count > 0) dest = Gates[0];
                if (dest < 0) break;
                FreightDestinations.Add(dest);
                _freight.Send(b.Id, dest, park);
            }
        }
    }

    private void OnLorryArrive(int id, bool failed, float travel) => _freight.Arrived(id, failed, travel);

    private static void NoteFreightSent(Building firm, float free) => FreightDesk.NoteSent(firm.FirmState, free);

    private static void NoteFreightDone(Building firm, bool failed, float travel) => FreightDesk.NoteDone(firm.FirmState, failed, travel);

    /// <summary>For tests: where each of this step's freight lorries was sent.</summary>
    internal List<int> FreightDestinations { get; } = [];
}
