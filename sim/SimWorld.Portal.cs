namespace OpenCity.Sim;

/// <summary>
/// Metro lines that leave the map. Where they cross the edge stands a portal, built along with the line: people from
/// outside board there and people bound for outside alight there, but nobody in the city can walk to it.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>Stands for the far end of a trip to or from outside where a trip by transit asks for a cell.</summary>
    private const int OffMap = RidePlan.OffMap;

    /// <summary>Whether a line may leave the map here, money aside: anywhere along the edge where a station could stand.</summary>
    public bool CanPlacePortal(Int2 cell) => MetroOpen && OnEdge(cell) && CanPlace(cell, BuildingKind.MetroPortal);

    public static bool OnEdge(Int2 c) => Grid.InBounds(c) && (c.X == 0 || c.Y == 0 || c.X == Grid.Size - 1 || c.Y == Grid.Size - 1);

    /// <summary>Lines that run to the outside.</summary>
    public int OutsideLines => Transit.Metro.OutsideLines;

    /// <summary>The stops under the clicked cells, or null when one of them is neither a stop nor a place for a portal. A new portal has no building yet.</summary>
    private List<int>? StopsUnder(Int2[] cells)
    {
        var ids = new List<int>();
        foreach (var c in cells)
        {
            if (BuildingOn(c) is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal } s) ids.Add(s.Id);
            else if (CanPlacePortal(c)) ids.Add(MetroNetwork.PlannedPortal(c));
            else return null;
        }
        return ids;
    }

    /// <summary>Puts up the portals that a line still lacks.</summary>
    private void BuildPortals(List<int> ids)
    {
        for (var i = 0; i < ids.Count; i++)
            if (ids[i] < 0) ids[i] = PutStop(Grid.FromIndex(~ids[i]), BuildingKind.MetroPortal).Id;
    }

    /// <summary>
    /// Someone gives up on transit somewhere in the city, or on the way in, and drives the rest. The time already lost
    /// stays in the commute. Where no road leads on, the trip has failed.
    /// </summary>
    private void DriveOn(int token, int from, int to, double start)
    {
        // a guest of an event is nobody the residents know of, and comes in a car of the guests' kind
        var guest = token < 0 && !IsOutsider(token);
        if (token >= 0 && StuckParkAndRider(token, from, ref to, start)) return;
        if (!guest && NeedsParking && HasSpaces(BoundFor(token)))
        {
            DriveOnAndPark(token, from, start);
            return;
        }
        if (!guest) ChangedToCar(token);
        if (from == OffMap)
        {
            if (GateFor(!guest && CarDoors(BoundFor(token)) is { Length: > 0 } doors ? doors : Doors.Street(to), token, inbound: true) is >= 0 and var gate)
            {
                _carpool.Join(gate, to, new(token, Lost: (float)(Clock.PhysicsSeconds - start)), guest ? KindVisitor : KindCommuter, comesIn: true, toLot: guest ? -1 : BoundFor(token));
                return;
            }
        }
        else
        {
            // to where the car is kept, for those who live on a walkway
            var lot = guest ? -1 : BoundFor(token);
            var goal = -1;
            if (lot < 0 && to != OffMap && token >= 0 && People.TryResolve(token, out var r) && HomeSpace(r, People.Home[r]) is not null) (to, lot, goal) = DriveHome(token, People.Home[r]);
            if (to == OffMap) to = GateFor(from, token, inbound: false);
            if (from >= 0 && to >= 0)
            {
                _carpool.Join(from, to, new(token, Lost: (float)(Clock.PhysicsSeconds - start), goal), guest ? KindVisitor : KindCar, comesIn: false, toLot: lot);
                return;
            }
        }
        PersonTripEnded(token, true, 0);
    }
}
