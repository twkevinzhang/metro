namespace OpenCity.Sim;

/// <summary>The firms' own lorries setting out; <see cref="FreightDesk"/> keeps track of them.</summary>
public sealed partial class SimWorld
{
    private readonly FreightDesk _freight;

    internal int LorriesOut(int firm) => _freight.LorriesOut(firm);

    private void SendFreight()
    {
        foreach (var b in Buildings)
        {
            if (b is null || !_freight.IsDue(b.Id, Rng)) continue;
            // asked one after the other, each only if it comes to that: looking up a drive settles it until the next refresh
            var dest = _freight.ParkFor(b.Id);
            if (dest < 0) dest = GateFor(b.AccessCell, b.Id, inbound: false);
            // a firm that cannot reach any gate still tries, and the failed delivery counts against its site
            if (dest < 0 && Gates.Count > 0) dest = Gates[0];
            if (dest < 0) continue;
            FreightDestinations.Add(dest);
            _freight.Send(b.Id, dest);
        }
    }

    private void OnLorryArrive(int id, bool failed, float travel) => _freight.Arrived(id, failed, travel);

    private static void NoteFreightSent(Building firm, float free) => FreightDesk.NoteSent(firm.FirmState, free);

    private static void NoteFreightDone(Building firm, bool failed, float travel) => FreightDesk.NoteDone(firm.FirmState, failed, travel);

    /// <summary>For tests: where each of this step's freight lorries was sent.</summary>
    internal List<int> FreightDestinations { get; } = [];
}
