namespace OpenCity.Sim;

/// <summary>Ways in and out of the map, as the rest of the city sees them; <see cref="OpenCity.Sim.Traffic"/> runs them.</summary>
public sealed partial class SimWorld
{
    public const int GateCarsPerLaneMinute = Traffic.GateCarsPerLaneMinute;
    /// <inheritdoc cref="Traffic.ApproachSeconds"/>
    public const float ApproachSeconds = Traffic.ApproachSeconds;

    /// <summary>Road cells that lead outside: the highway's ends first.</summary>
    public IReadOnlyList<int> Gates => Traffic.Gates;

    public bool IsGate(int cell) => Traffic.IsGate(cell);

    /// <summary>The highway's ends belong to the map: the player can neither remove them nor does he pay for them, and they let everyone through.</summary>
    private bool IsFixedGate(int cell) => cell >= 0 && (cell == OutsideCell || cell == OutsideCell2);

    /// <summary>Cars standing outside the player's gates, waiting to be let in.</summary>
    public int QueuedOutside => Traffic.QueuedOutside(Clock.PhysicsSeconds);

    /// <summary>How many people from outside the city's firms can win over; the jobs beyond that are for residents.</summary>
    public int OutsiderLimit => ResidentLife.OutsiderLimit(Jobs, wideOpen: OutsideLines > 0 || ExpresswayIntoTown);

    /// <summary>Whether a road network leads outside.</summary>
    private bool LeadsOutside(int component) => Traffic.LeadsOutside(component);

    /// <summary>Which way off the map a gate lies.</summary>
    public static Dir4 GateSide(int gate) => Edge.SideOf(gate);

    /// <inheritdoc cref="Traffic.GateWait"/>
    private float GateWait(int gate) => Traffic.GateWait(gate);

    /// <inheritdoc cref="Traffic.GateFor"/>
    public int GateFor(int cell, int who, bool inbound) => Traffic.GateFor(cell, who, inbound);

    /// <summary>The same for a building.</summary>
    private int GateFor(Doorway[] doors, int who, bool inbound) => Traffic.GateFor(doors, who, inbound);

    /// <summary>For tests: sends a car in from outside.</summary>
    internal void EnterCity(int gate, int dest, int owner, byte kind) => Dispatch(new TripRequest(TripOwner.Of(owner), kind, gate, dest, FromOutside: true));
}
