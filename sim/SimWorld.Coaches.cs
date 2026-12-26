namespace OpenCity.Sim;

/// <summary>What the player gets to know of a coach terminal.</summary>
/// <param name="Balance">Yesterday's fares less what the coaches and the terminal cost; null before it has seen a midnight.</param>
public readonly record struct CoachReport(int Coaches, int RidersYesterday, int WaitingOutside, int WaitingHere, long? Balance, CoachTrouble Trouble);

/// <summary>Coach terminals: what logistics parks are to goods, for people. Their coaches run in <see cref="BusService"/>.</summary>
public sealed partial class SimWorld
{
    private void OpenTerminal(Building b)
    {
        Transit.Buses.AddTerminal(b.Id, BusNetwork.DefaultBuses, Clock.PhysicsSeconds);
        ForgetCrosswalks();
    }

    private void CoachesAfterChange()
    {
        Transit.Buses.RouteCoaches(Clock.PhysicsSeconds);
        ForgetCrosswalks();
    }

    /// <summary>Sets how many coaches a terminal runs, 1 to 20.</summary>
    public bool SetCoaches(int terminal, int count) => Buses.CoachesOf(terminal) is { } line && Transit.Buses.SetBuses(line.Id, count, Clock.PhysicsSeconds);

    public CoachReport? CoachesOf(int terminal)
    {
        if (Buses.CoachesOf(terminal) is not { } line) return null;
        var (outside, here) = Transit.Buses.WaitingFor(line);
        return new(line.Buses, line.RidersYesterday, outside, here, line.BalanceYesterday - Specs.CoachTerminalUpkeep, Transit.Buses.TroubleOf(line));
    }

    /// <summary>The roads coaches from a terminal with its stop on this cell would drive, out of the map and back; empty when they could not.</summary>
    public List<int> CoachPath(int door) => Transit.Buses.CoachGateFrom(door) is >= 0 and var gate ? Transit.Buses.RouteThrough([door, gate], false) : [];
}
