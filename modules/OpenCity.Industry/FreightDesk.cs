namespace OpenCity.Sim;

/// <summary>
/// The firms' own lorries: who has a load and a lorry to carry it, where it goes, and how the trip counts for the firm.
/// Factories take their goods to a logistics park, which passes on as many loads as it was brought: to the malls that order
/// from it, and out of town. Who orders is not its business, but the lorries and the loads are the same for both.
/// </summary>
/// <param name="firms">What is kept about each firm, by building number.</param>
/// <param name="send">Puts a lorry on the road. One that ends where it starts is back before this returns.</param>
/// <param name="ended">Hears how each trip ended; nothing comes of it here.</param>
public sealed class FreightDesk(IBuildings buildings, IReadOnlyList<FirmState?> firms, ITravelTimes drives, SimClock clock, LorryFleet fleet, Action<TripRequest> send, Action<HaulEnded>? ended = null)
{
    private const int RoundWrap = 90_000_000;

    private sealed class Round
    {
        public required int Firm;
        /// <summary>Tells the firm from a later one under the same number.</summary>
        public required FirmState State;
        public int At;
        /// <summary>The road cell it set out from, and the building its goods are for.</summary>
        public int From, To;
        /// <summary>The freight station by which they leave town, -1 for a gate.</summary>
        public int Station;
        /// <summary>What is kept about the park the goods are for, null when they leave town. A later park under its number has none of them.</summary>
        public FirmState? ParkState;
        /// <summary>The goods came out of the firm's own yard.</summary>
        public bool FromYard;
        /// <summary>Seconds the round so far would have taken on empty streets, and did take.</summary>
        public float Free, Took;
        public double Started;
        public readonly Queue<int> Stops = new();
    }

    private readonly Dictionary<int, Round> _rounds = [];
    private int _nextRound;
    /// <summary>Lorries out under each building number. One that belonged to a firm since pulled down still counts, against whoever has its number now.</summary>
    private readonly Dictionary<int, int> _lorryOut = [];

    /// <summary>Lorries of parks that are on their way back or loading, by building number, and until when.</summary>
    private readonly Dictionary<int, List<(double Until, FirmState State)>> _resting = [];
    /// <summary>Lorries of parks that are out for a mall, by the number of their trip.</summary>
    private readonly Dictionary<int, (int Firm, FirmState State)> _lent = [];

    /// <summary>The number the next lorry sent gets, the one <see cref="Arrived"/> is told.</summary>
    public int NextRound => _nextRound;

    /// <summary>Loads that left town today, those of parks since pulled down included.</summary>
    public int ExportsToday { get; set; }

    /// <summary>Lorries on the road.</summary>
    public int LorriesOut(int firm) => _lorryOut.GetValueOrDefault(firm);

    /// <summary>Lorries that could set out this moment.</summary>
    public int FreeLorries(int firm)
    {
        var resting = _resting.TryGetValue(firm, out var list) ? list.Count(r => r.Until > clock.PhysicsSeconds && r.State == firms[firm]) : 0;
        return Math.Max(0, fleet.Lorries(buildings.Lot(firm).Industry, buildings.Level(firm)) - LorriesOut(firm) - resting);
    }

    private void LorryBack(int firm)
    {
        if (LorriesOut(firm) <= 1) _lorryOut.Remove(firm);
        else _lorryOut[firm]--;
    }

    /// <summary>A park's lorry is unloaded: it still has to drive back and load.</summary>
    /// <param name="back">Seconds the way back takes. Nobody sees it drive.</param>
    private void Rest(int firm, FirmState state, float back)
    {
        if (!_resting.TryGetValue(firm, out var list)) _resting[firm] = list = [];
        list.RemoveAll(r => r.Until <= clock.PhysicsSeconds);
        list.Add((clock.PhysicsSeconds + back + fleet.LoadSeconds, state));
    }

    private bool Works(int firm, out IndustryKind kind)
    {
        kind = IndustryKind.None;
        if (!buildings.Exists(firm) || buildings.Abandoned(firm) || buildings.Occupants(firm) == 0) return false;
        if (buildings.Lot(firm) is not { Zone: ZoneType.Industrial, AccessCell: >= 0, Industry: var k }) return false;
        kind = k;
        return FirmSpecs.RunsLorries(k);
    }

    /// <summary>A factory's work of one city step. It stops once a load is ready that no lorry has come for.</summary>
    public void Pack(int firm)
    {
        if (!Works(firm, out var kind) || kind == IndustryKind.Logistics) return;
        var state = firms[firm]!;
        // factories that opened together must not all ship at the same moment
        if (state.Packed < 0) state.Packed = (uint)buildings.Lot(firm).Seed * 2654435769u / (float)uint.MaxValue * 0.99f;
        if (state.Packed < 1) state.Packed += FirmSpecs.LoadsPerStep(kind) * buildings.Level(firm) * fleet.FactoryLoads;
    }

    /// <summary>Whether there is a load and a lorry to take it.</summary>
    /// <param name="keep">Loads a park holds back from going out of town, for the malls.</param>
    public bool IsDue(int firm, int keep = 0) =>
        Works(firm, out var kind) && (kind == IndustryKind.Logistics ? firms[firm]!.Waiting > keep : firms[firm]!.Packed >= 1) && FreeLorries(firm) > 0;

    /// <summary>Whether a park has a load and a lorry for a mall.</summary>
    public bool CanServe(int park) => firms[park]!.Waiting > 0 && FreeLorries(park) > 0;

    /// <summary>The logistics park this firm ships to, the one it reaches soonest whatever its load, as long as it has room. -1 for a park itself, whose goods go out of town, and when there is no such park in reach.</summary>
    public int ParkFor(int firm)
    {
        if (buildings.Lot(firm) is not { Industry: not IndustryKind.Logistics } from) return -1;
        var best = float.PositiveInfinity;
        var found = -1;
        for (var id = 0; id < buildings.Count; id++)
        {
            if (!buildings.Exists(id) || buildings.Lot(id) is not { Industry: IndustryKind.Logistics, AccessCell: >= 0 } park) continue;
            if (buildings.Abandoned(id) || !buildings.HasUtilities(id) || buildings.Occupants(id) <= 0) continue;
            if (firms[id]!.Waiting + firms[id]!.Arriving >= buildings.Level(id) * FirmSpecs.LoadsPerLevel) continue;
            var time = drives.Seconds(Doors.ForCars(from.Doors), Doors.ForCars(park.Doors));
            if (time >= best) continue;
            (best, found) = (time, id);
        }
        return found;
    }

    /// <summary>Sends one of the firm's lorries off with a load.</summary>
    /// <param name="dest">The road cell to go to.</param>
    /// <param name="park">The logistics park there that takes the goods in, -1 when they leave town.</param>
    /// <param name="mall">The mall there that takes them in instead of a park.</param>
    /// <param name="door">The road cell at the door it comes out of, -1 for the main one.</param>
    /// <param name="station">The freight station there, for goods that leave town by it.</param>
    public void Send(int firm, int dest, int park = -1, int mall = -1, int door = -1, int station = -1)
    {
        var state = firms[firm]!;
        var from = door >= 0 ? door : buildings.Lot(firm).AccessCell;
        var round = new Round { Firm = firm, State = state, At = from, From = from, To = park >= 0 ? park : mall >= 0 ? mall : HaulEnded.Outside, Station = station, Started = clock.PhysicsSeconds };
        if (buildings.Lot(firm).Industry == IndustryKind.Logistics)
        {
            round.FromYard = true;
            state.Waiting--;
            state.Leaving++;
        }
        else state.Packed--;
        if (park >= 0)
        {
            round.ParkState = firms[park]!;
            round.ParkState.Arriving++;
        }
        round.Stops.Enqueue(dest);
        var id = _nextRound;
        _nextRound = (_nextRound + 1) % RoundWrap;
        // on the books before it leaves: it may be back before DriveOn returns
        _rounds[id] = round;
        _lorryOut[firm] = LorriesOut(firm) + 1;
        DriveOn(id, round);
    }

    /// <summary>One of a park's lorries is off to a mall with one of its loads. Has to be told before it sets out: it may be there at once.</summary>
    /// <param name="trip">The number of the trip, for <see cref="Returned"/>.</param>
    public void Lend(int park, int trip)
    {
        var state = firms[park]!;
        state.Waiting--;
        state.Leaving++;
        _lent[trip] = (park, state);
        _lorryOut[park] = LorriesOut(park) + 1;
    }

    /// <summary>A lorry that was lent has ended its trip, however that went.</summary>
    /// <param name="back">Seconds it takes to drive home, 0 when it is there already.</param>
    /// <param name="delivered">False when the mall never got the load: it goes back into the yard.</param>
    public void Returned(int trip, float back, bool delivered)
    {
        if (!_lent.Remove(trip, out var lorry)) return;
        lorry.State.Leaving--;
        if (!delivered) lorry.State.Waiting++;
        LorryBack(lorry.Firm);
        Rest(lorry.Firm, lorry.State, back);
    }

    private void DriveOn(int id, Round round)
    {
        var dest = round.Stops.Dequeue();
        round.Free += Math.Max(1, Grid.FromIndex(round.At).ManhattanTo(Grid.FromIndex(dest))) * Grid.CellMeters / Shared.FreeFlowSpeed + FirmSpecs.LegSeconds;
        var from = round.At;
        round.At = dest;
        send(new TripRequest(new(TripPurpose.Freight, id), VehicleKinds.Truck, from, dest, FromLot: round.Firm, ToLot: round.To >= 0 ? round.To : round.Station));
    }

    /// <summary>A lorry is where it was sent, or failed to get there.</summary>
    public void Arrived(int id, bool failed, float travel)
    {
        if (!_rounds.Remove(id, out var round)) return;
        var over = failed || round.Stops.Count == 0;
        if (over) Unload(round, failed);
        if (!buildings.Exists(round.Firm) || firms[round.Firm] != round.State || buildings.Abandoned(round.Firm))
        {
            LorryBack(round.Firm);
            return;
        }
        round.Took = failed ? round.Free * Shared.FreightAwful : round.Took + travel;
        if (over)
        {
            LorryBack(round.Firm);
            if (round.FromYard) Rest(round.Firm, round.State, failed ? round.Free : round.Took);
            CountRound(round.State, round.Free, round.Took);
            ended?.Invoke(new(round.Firm, round.To, round.From, round.At, round.Free, round.Took, failed));
            return;
        }
        _rounds[id] = round;
        DriveOn(id, round);
    }

    /// <summary>What becomes of the goods. The firm they came from may be gone by now, and so may the park.</summary>
    private void Unload(Round round, bool failed)
    {
        if (round.ParkState is { } park)
        {
            park.Arriving--;
            if (!failed) park.Waiting++;
        }
        if (!round.FromYard) return;
        round.State.Leaving--;
        if (failed)
        {
            round.State.Waiting++;
            return;
        }
        // a park sends its own rounds nowhere but out of town
        round.State.ExportsToday++;
        ExportsToday++;
    }

    /// <summary>Ends the day for what left town.</summary>
    /// <returns>How many loads that was.</returns>
    public int CloseExports()
    {
        foreach (var firm in firms)
            if (firm is not null) (firm.ExportsYesterday, firm.ExportsToday) = (firm.ExportsToday, 0);
        var loads = ExportsToday;
        ExportsToday = 0;
        return loads;
    }

    /// <summary>A lorry stuck out there since long ago counts against its firm every day. Due before the day's figures are drawn up.</summary>
    public void CountStuck()
    {
        foreach (var r in _rounds.Values)
        {
            if (clock.PhysicsSeconds - r.Started <= r.Free * Shared.FreightAwful) continue;
            CountRound(r.State, r.Free, r.Free * Shared.FreightAwful);
            if (buildings.Exists(r.Firm) && firms[r.Firm] == r.State) ended?.Invoke(new(r.Firm, r.To, r.From, r.At, r.Free, r.Free * Shared.FreightAwful, Failed: true));
        }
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
