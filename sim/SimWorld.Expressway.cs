namespace OpenCity.Sim;

/// <summary>Whether elevated roads carry people from the highway into town.</summary>
public sealed partial class SimWorld
{
    private int _expresswayLookedAt = -1;
    private bool _expresswayIntoTown;

    /// <summary>Whether one can drive from an interchange on the highway along its elevated road to a street with homes, shops or firms on it, and back, without the highway in between.</summary>
    public bool ExpresswayIntoTown
    {
        get
        {
            if (_expresswayLookedAt == CityVersion) return _expresswayIntoTown;
            _expresswayLookedAt = CityVersion;
            return _expresswayIntoTown = LeadsIntoTown();
        }
    }

    private bool LeadsIntoTown()
    {
        HashSet<int>? doors = null;
        foreach (var it in Roads.Interchanges)
        {
            var under = Grid.Index(it.Centre);
            if (it.Aloft == Aloft.None || !Roads.Highway[under]) continue;
            doors ??= [.. Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false }).SelectMany(b => b!.Doors).Select(d => d.Cell)];
            var there = DrivenOffHighway(RoadNetwork.Deck(under), back: false);
            var back = DrivenOffHighway(RoadNetwork.Deck(under), back: true);
            if (doors.Any(d => there[d] && back[d])) return true;
        }
        return false;
    }

    /// <summary>The roads that can be reached from one, or from which that one can be, by every road but the highway.</summary>
    private bool[] DrivenOffHighway(int from, bool back)
    {
        var seen = new bool[RoadNetwork.NodeCount];
        var open = new Stack<int>([from]);
        seen[from] = true;
        while (open.TryPop(out var at))
            for (var d = 0; d < 4; d++)
            {
                var next = Roads.Neighbor(at, d);
                if (next < 0 || seen[next] || Roads.Highway[next] || !(back ? Leads(next, at) : Roads.LinkExists(RoadNetwork.LinkId(at, d)))) continue;
                seen[next] = true;
                open.Push(next);
            }
        return seen;

        bool Leads(int a, int b)
        {
            for (var d = 0; d < 4; d++)
                if (RoadNetwork.LinkId(a, d) is var link && Roads.LinkTo(link) == b && Roads.LinkExists(link)) return true;
            return false;
        }
    }
}
