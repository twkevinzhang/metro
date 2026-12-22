namespace OpenCity.Sim;

/// <summary>
/// The firms' own lorries: which firm's turn it is, where its goods go, and how the trip counts for it. Restocking malls is
/// not its business, though a park's trips to them count towards the same figures.
/// </summary>
/// <param name="firms">What is kept about each firm, by building number.</param>
/// <param name="send">Puts a lorry on the road. One that ends where it starts is back before this returns.</param>
public sealed class FreightDesk(IBuildings buildings, IReadOnlyList<FirmState?> firms, ITravelTimes drives, SimClock clock, LorryFleet fleet, Action<TripRequest> send)
{
    private const int RoundWrap = 90_000_000;

    private sealed class Round
    {
        public required int Firm;
        /// <summary>Tells the firm from a later one under the same number.</summary>
        public required FirmState State;
        public int At;
        /// <summary>Seconds the round so far would have taken on empty streets, and did take.</summary>
        public float Free, Took;
        public double Started;
        public readonly Queue<int> Stops = new();
    }

    private readonly Dictionary<int, Round> _rounds = [];
    private int _nextRound;
    /// <summary>Lorries out under each building number. One that belonged to a firm since pulled down still counts, against whoever has its number now.</summary>
    private readonly Dictionary<int, int> _lorryOut = [];

    public int LorriesOut(int firm) => _lorryOut.GetValueOrDefault(firm);

    private void LorryBack(int firm)
    {
        if (LorriesOut(firm) <= 1) _lorryOut.Remove(firm);
        else _lorryOut[firm]--;
    }

    /// <summary>Whether a lorry of this building sets out now. Every working firm throws the dice, even one with no lorry left to send.</summary>
    public bool IsDue(int firm, Random dice)
    {
        if (!buildings.Exists(firm) || buildings.Abandoned(firm) || buildings.Occupants(firm) == 0) return false;
        if (buildings.Lot(firm) is not { Zone: ZoneType.Industrial, AccessCell: >= 0, Industry: var kind }) return false;
        var level = buildings.Level(firm);
        // a park's own fleet runs to the highway whether or not malls order from it; their restocking comes on top
        if (dice.NextDouble() > FirmSpecs.FreightRate(kind) * level * fleet.Pace(kind)) return false;
        return LorriesOut(firm) < fleet.Lorries(kind, level);
    }

    /// <summary>The road cell of the logistics park this firm ships to, the one it reaches soonest whatever its load. -1 when it has to go out of town: a park itself, or no park in reach.</summary>
    public int ParkFor(int firm)
    {
        if (buildings.Lot(firm) is not { Industry: not IndustryKind.Logistics, AccessCell: var from }) return -1;
        var best = float.PositiveInfinity;
        var found = -1;
        for (var id = 0; id < buildings.Count; id++)
        {
            if (!buildings.Exists(id) || buildings.Lot(id) is not { Industry: IndustryKind.Logistics, AccessCell: >= 0 and var park }) continue;
            if (buildings.Abandoned(id) || !buildings.HasUtilities(id) || buildings.Occupants(id) <= 0) continue;
            var time = drives.TravelSeconds(from, park);
            if (time >= best) continue;
            (best, found) = (time, park);
        }
        return found;
    }

    /// <summary>Sends one of the firm's lorries to a logistics park or out of town.</summary>
    public void Send(int firm, int dest)
    {
        var round = new Round { Firm = firm, State = firms[firm]!, At = buildings.Lot(firm).AccessCell, Started = clock.PhysicsSeconds };
        round.Stops.Enqueue(dest);
        var id = _nextRound;
        _nextRound = (_nextRound + 1) % RoundWrap;
        // on the books before it leaves: it may be back before DriveOn returns
        _rounds[id] = round;
        _lorryOut[firm] = LorriesOut(firm) + 1;
        DriveOn(id, round);
    }

    private void DriveOn(int id, Round round)
    {
        var dest = round.Stops.Dequeue();
        round.Free += Math.Max(1, Grid.FromIndex(round.At).ManhattanTo(Grid.FromIndex(dest))) * Grid.CellMeters / Shared.FreeFlowSpeed + FirmSpecs.LegSeconds;
        var from = round.At;
        round.At = dest;
        send(new TripRequest(new(TripPurpose.Freight, id), VehicleKinds.Truck, from, dest));
    }

    /// <summary>A lorry is where it was sent, or failed to get there.</summary>
    public void Arrived(int id, bool failed, float travel)
    {
        if (!_rounds.Remove(id, out var round)) return;
        if (!buildings.Exists(round.Firm) || firms[round.Firm] != round.State || buildings.Abandoned(round.Firm))
        {
            LorryBack(round.Firm);
            return;
        }
        round.Took = failed ? round.Free * Shared.FreightAwful : round.Took + travel;
        if (failed || round.Stops.Count == 0)
        {
            LorryBack(round.Firm);
            CountRound(round.State, round.Free, round.Took);
            return;
        }
        _rounds[id] = round;
        DriveOn(id, round);
    }

    /// <summary>A lorry stuck out there since long ago counts against its firm every day. Due before the day's figures are drawn up.</summary>
    public void CountStuck()
    {
        foreach (var r in _rounds.Values)
            if (clock.PhysicsSeconds - r.Started > r.Free * Shared.FreightAwful) CountRound(r.State, r.Free, r.Free * Shared.FreightAwful);
    }

    private static void CountRound(FirmState firm, float free, float took)
    {
        NoteSent(firm, free);
        firm.FreightTripsToday++;
        firm.FreightActualToday += took;
    }

    /// <summary>A lorry sets out from a firm: what a trip like it takes on empty streets feeds the firm's average.</summary>
    public static void NoteSent(FirmState firm, float free) =>
        firm.FreightMean = firm.FreightMean <= 0 ? free : firm.FreightMean + (free - firm.FreightMean) * FirmSpecs.FreightMeanStep;

    /// <summary>A lorry of the firm has ended its trip; one that never got through counts as the worst a trip can be.</summary>
    public static void NoteDone(FirmState firm, bool failed, float travel)
    {
        firm.FreightTripsToday++;
        firm.FreightActualToday += failed ? firm.FreightMean * Shared.FreightAwful : travel;
    }
}
