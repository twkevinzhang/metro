namespace OpenCity.Sim;

/// <summary>
/// Underground lines between stations. A traveller takes the metro when walking + waiting + riding beats
/// the current (congestion-aware) driving estimate; riders never touch the road network.
/// </summary>
public sealed class MetroNetwork
{
    public const int StationCost = 8_000;
    public const int StationUpkeep = 150;
    public const int LineCostPerCell = 60;
    public const int WalkRadiusCells = 6;
    public const float WalkSpeed = 1.4f;
    public const float TrainSpeed = 22f;
    public const float WaitSeconds = 60f;
    public const float StopSeconds = 40f;
    public const float ParkingSeconds = 60f;
    public const int Fare = 2;

    /// <summary>Pairs of station building ids.</summary>
    public readonly List<(int a, int b)> Lines = [];
    public int Version { get; private set; }
    public int RidersToday { get; internal set; }
    public int RidersYesterday { get; internal set; }

    internal readonly PriorityQueue<(int owner, float travel), double> InTransit = new();

    internal void Touch() => Version++;

    public bool Connected(int a, int b) => Lines.Exists(l => (l.a == a && l.b == b) || (l.a == b && l.b == a));

    /// <summary>Ride length in cells and hop count from station a to b over the line graph, or null.</summary>
    internal (int cells, int hops)? Route(int from, int to, List<Building?> buildings)
    {
        if (from == to) return (0, 0);
        var dist = new Dictionary<int, int> { [from] = 0 };
        var hops = new Dictionary<int, int> { [from] = 0 };
        var pq = new PriorityQueue<int, int>();
        pq.Enqueue(from, 0);
        while (pq.TryDequeue(out var s, out var d))
        {
            if (s == to) return (d, hops[s]);
            if (d > dist[s]) continue;
            foreach (var (a, b) in Lines)
            {
                var n = a == s ? b : b == s ? a : -1;
                if (n < 0 || buildings[n] is not { } nb || buildings[s] is not { } sb) continue;
                var nd = d + nb.Cell.ManhattanTo(sb.Cell);
                if (dist.TryGetValue(n, out var old) && old <= nd) continue;
                dist[n] = nd;
                hops[n] = hops[s] + 1;
                pq.Enqueue(n, nd);
            }
        }
        return null;
    }
}
