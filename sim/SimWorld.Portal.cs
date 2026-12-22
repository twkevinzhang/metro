namespace OpenCity.Sim;

/// <summary>
/// Metro lines that leave the map. Where they cross the edge stands a portal, built along with the line: people from
/// outside board there and people bound for outside alight there, but nobody in the city can walk to it.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>Stands for the far end of a trip to or from outside where a trip by transit asks for a cell.</summary>
    private const int OffMap = RidePlan.OffMap;
    /// <summary>People a line from outside brings to open jobs near its stations per city step, on top of those who come anyway.</summary>
    public const int HiresPerOutsideLine = 40;
    public const float OutsiderShareByMetro = 0.7f;

    /// <summary>Whether a line may leave the map here, money aside: anywhere along the edge where a station could stand.</summary>
    public bool CanPlacePortal(Int2 cell) => OnEdge(cell) && CanPlace(cell, BuildingKind.MetroPortal);

    public static bool OnEdge(Int2 c) => Grid.InBounds(c) && (c.X == 0 || c.Y == 0 || c.X == Grid.Size - 1 || c.Y == Grid.Size - 1);

    public bool IsPortal(int buildingId) => Buildings.ElementAtOrDefault(buildingId) is { Kind: BuildingKind.MetroPortal };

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
        if (token >= 0 && People.TryResolve(token, out var who)) People.Ride[who] = ShopMode.Car;
        if (from == OffMap)
        {
            if (GateFor(to, token, inbound: true) is >= 0 and var gate)
            {
                Share(gate, to, token, KindCommuter, true, (float)(Clock.PhysicsSeconds - start));
                return;
            }
        }
        else
        {
            if (to == OffMap) to = GateFor(from, token, inbound: false);
            if (from >= 0 && to >= 0)
            {
                Share(from, to, token, KindCar, false, (float)(Clock.PhysicsSeconds - start));
                return;
            }
        }
        FinishTrip(token, true, 0);
    }

    /// <summary>Every line from outside fills open jobs within a walk of the stations it leads to, changes included.</summary>
    private void HireByMetro(ref int left)
    {
        foreach (var line in Metro.Lines)
        {
            if (Transit.Metro.PortalOf(line) is not (>= 0 and var portal)) continue;
            var reached = Transit.Metro.ReachedFrom(portal);
            var budget = Math.Min(HiresPerOutsideLine * GrowthPace, left);
            foreach (var id in _vacant)
            {
                if (budget <= 0) break;
                var job = Buildings[id]!;
                var door = Grid.FromIndex(job.AccessCell);
                if (!Array.Exists(reached, s => s.ManhattanTo(door) <= MetroNetwork.WalkRadiusCells)) continue;
                for (var room = (job.Capacity - job.Occupants) / 4; room > 0 && budget > 0; room--, budget--, left--) NewResident(Residents.Outside, id);
            }
        }
    }
}
