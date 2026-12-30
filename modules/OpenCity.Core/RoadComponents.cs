namespace OpenCity.Sim;

/// <summary>Which roads hang together: two road cells with the same number can be driven between, one-way streets aside.</summary>
public sealed class RoadComponents(RoadNetwork roads)
{
    private readonly int[] _component = new int[RoadNetwork.NodeCount];

    /// <summary>Call after roads change; until then the numbers are those of before, and before the first call all 0.</summary>
    public void Recompute()
    {
        Array.Fill(_component, -1);
        var next = 0;
        var stack = new Stack<int>();
        for (var c = 0; c < RoadNetwork.NodeCount; c++)
        {
            if (roads.Lanes[c] == 0 || _component[c] >= 0) continue;
            _component[c] = next;
            stack.Push(c);
            while (stack.Count > 0)
            {
                var u = stack.Pop();
                for (var d = 0; d < 4; d++)
                {
                    var n = roads.Neighbor(u, d);
                    if (n < 0 || roads.Lanes[n] == 0 || _component[n] >= 0 || !roads.Meets(u, n)) continue;
                    _component[n] = next;
                    stack.Push(n);
                }
            }
            next++;
        }
    }

    /// <summary>The number of the network a road cell belongs to, or -1 where there is no road.</summary>
    public int Of(int roadCell) => roadCell < 0 ? -1 : _component[roadCell];

    /// <summary>Whether one can drive from any of these doors to any of those.</summary>
    public bool Meet(Doorway[] a, Doorway[] b)
    {
        foreach (var x in a)
        foreach (var y in b)
            if (Of(x.Cell) == Of(y.Cell)) return true;
        return false;
    }

    /// <summary>Whether any of these doors is on one of the networks.</summary>
    public bool AnyOf(Doorway[] doors, IReadOnlySet<int> networks)
    {
        foreach (var d in doors) if (networks.Contains(Of(d.Cell))) return true;
        return false;
    }
}
