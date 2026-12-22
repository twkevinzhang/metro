namespace OpenCity.Sim;

/// <summary>
/// Metro lines that leave the map. Where they cross the edge stands a portal, built along with the line: people from
/// outside board there and people bound for outside alight there, but nobody in the city can walk to it.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>Stands for the far end of a trip to or from outside where a trip by transit asks for a cell.</summary>
    private const int OffMap = Residents.Outside;
    /// <summary>People a line from outside brings to open jobs near its stations per city step, on top of those who come anyway.</summary>
    public const int HiresPerOutsideLine = 40;
    public const float OutsiderShareByMetro = 0.7f;

    /// <summary>Whether a line may leave the map here, money aside: anywhere along the edge where a station could stand.</summary>
    public bool CanPlacePortal(Int2 cell) => OnEdge(cell) && CanPlace(cell, BuildingKind.MetroPortal);

    public static bool OnEdge(Int2 c) => Grid.InBounds(c) && (c.X == 0 || c.Y == 0 || c.X == Grid.Size - 1 || c.Y == Grid.Size - 1);

    public bool IsPortal(int buildingId) => Buildings.ElementAtOrDefault(buildingId) is { Kind: BuildingKind.MetroPortal };

    /// <summary>Lines that run to the outside.</summary>
    public int OutsideLines => Metro.Lines.Count(l => PortalOf(l) >= 0);

    /// <summary>The portal a line runs to, or -1.</summary>
    private int PortalOf(MetroLine line) => IsPortal(line.Stations[0]) ? line.Stations[0] : IsPortal(line.Stations[^1]) ? line.Stations[^1] : -1;

    /// <summary>A station or portal; both are stops of a line.</summary>
    private Building? Stop(int id) => Buildings.ElementAtOrDefault(id) is { Kind: BuildingKind.MetroStation or BuildingKind.MetroPortal } s ? s : null;

    // While a line is only being planned its new portals have no building yet: they go by the negative of their cell.
    private static int PlannedPortal(Int2 cell) => ~Grid.Index(cell);
    private Int2 StopCell(int id) => id < 0 ? Grid.FromIndex(~id) : Buildings[id]!.Cell;

    /// <summary>Whether these stops make a line: portals only at the ends, never on a loop, and something in between for the city.</summary>
    private bool PortalsFit(List<int> ids, bool loop)
    {
        bool Outside(int id) => id < 0 || IsPortal(id);
        if (!ids.Exists(Outside)) return true;
        return !loop && !ids.TrueForAll(Outside) && !ids[1..^1].Exists(Outside);
    }

    private void BuildPortals(List<int> ids)
    {
        for (var i = 0; i < ids.Count; i++)
            if (ids[i] < 0) ids[i] = PutStop(StopCell(ids[i]), BuildingKind.MetroPortal).Id;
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
            if (PortalOf(line) is not (>= 0 and var portal)) continue;
            var reached = Metro.Served.Where(s => !IsPortal(s) && float.IsFinite(Metro.Plan(portal, s, out _))).Select(s => Buildings[s]!.Cell).ToArray();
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
