namespace OpenCity.Sim;

/// <summary>How bad the traffic was on every road in each hour of a day. Roads that ran freely are not listed.</summary>
internal sealed class JamDay
{
    public const int Hours = 24;

    /// <summary>Road by road from the lowest number up, and the traffic on each, 255 = standstill.</summary>
    public readonly (int[] Links, byte[] Jams)[] At = new (int[], byte[])[Hours];

    public JamDay() => Array.Fill(At, ([], []));
}

/// <summary>The traffic of today and yesterday, hour by hour, for the player to look back at.</summary>
internal sealed class JamLog
{
    /// <summary>Less than this is what a road is like on any day.</summary>
    private const float Least = 0.1f;

    public JamDay Today { get; private set; } = new();
    public JamDay Yesterday { get; private set; } = new();

    private readonly List<int> _links = [];
    private readonly List<byte> _jams = [];

    /// <summary>At the end of an hour: writes down what the roads are like.</summary>
    public void Read(RoadNetwork roads, Traffic traffic, int hour)
    {
        _links.Clear();
        _jams.Clear();
        for (var cell = 0; cell < RoadNetwork.NodeCount; cell++)
        {
            if (roads.Lanes[cell] == 0) continue;
            for (var d = 0; d < 4; d++)
            {
                var link = RoadNetwork.LinkId(cell, d);
                if (traffic.Congestion(link) is var jam && jam < Least) continue;
                _links.Add(link);
                _jams.Add((byte)MathF.Round(jam * 255));
            }
        }
        Today.At[hour] = ([.. _links], [.. _jams]);
    }

    public void DayEnds() => (Yesterday, Today) = (Today, new());

    public byte[]? Capture()
    {
        JamDay[] days = [Today, Yesterday];
        if (days.All(d => d.At.All(h => h.Links.Length == 0))) return null;
        return Packed.Write(w =>
        {
            foreach (var (links, jams) in days.SelectMany(d => d.At))
            {
                w.Write7BitEncodedInt(links.Length);
                for (var i = 0; i < links.Length; i++) w.Write7BitEncodedInt(links[i] - (i > 0 ? links[i - 1] : 0));
                w.Write(jams);
            }
        });
    }

    public void Restore(byte[]? saved) => Packed.Read(saved, r =>
    {
        foreach (var day in new[] { Today, Yesterday })
            for (var h = 0; h < JamDay.Hours; h++)
            {
                var links = new int[r.Read7BitEncodedInt()];
                for (var i = 0; i < links.Length; i++) links[i] = r.Read7BitEncodedInt() + (i > 0 ? links[i - 1] : 0);
                day.At[h] = (links, r.ReadBytes(links.Length));
            }
    });
}
