namespace OpenCity.Sim;

/// <summary>
/// Fixed lights where a street has priority: it has more of the round green, what crosses it less, and one junction follows on
/// the other so that whoever drives along it waits as little as can be, both ways taken together. Everywhere else
/// <see cref="SignalTimetable"/> holds. The same roads always give the same lights, whichever street was given priority first.
/// </summary>
internal sealed class Arterials(RoadNetwork roads)
{
    /// <summary>Share of the round that a street with priority has green; where two of them cross each has half.</summary>
    public const double Share = 0.65;

    /// <summary>Into how many moments a round is divided, to begin a green at and to set off at.</summary>
    private const int Moments = 20;
    /// <summary>How often a street's junctions are gone through, and how many on either side of one count for it.</summary>
    private const int Rounds = 2, Around = 3;
    /// <summary>Seconds a stop costs besides the wait.</summary>
    private const double PullAway = 1;

    /// <summary>When the street from east to west gets green, within the round, and for how long.</summary>
    private readonly record struct Light(double Start, double Green);

    private sealed record Table(int Version, double Cycle, Dictionary<int, Light> Lights);

    /// <summary>A street with priority: all its road from the first junction to the last, those junctions, and the seconds from each to the next and back; infinite where nobody may drive that way.</summary>
    private sealed record Street(int Axis, List<int> Road, List<int> Junctions, List<double> There, List<double> Back);

    private readonly object _reckoning = new();
    private volatile Table? _table;

    /// <inheritdoc cref="SignalTimetable.GreenAxis"/>
    public int GreenAxis(int cell, double now, double cycle) =>
        Find(cell, cycle) is { } light ? Into(now - light.Start, cycle) < light.Green ? 0 : 1 : SignalTimetable.GreenAxis(cell, now, cycle);

    /// <inheritdoc cref="SignalTimetable.NextGreen"/>
    public double NextGreen(int cell, int dir, double t, double cycle)
    {
        if (Find(cell, cycle) is not { } light) return SignalTimetable.NextGreen(cell, dir, t, cycle);
        var into = Into(t - light.Start, cycle);
        return (dir & 1) == 0 ? into < light.Green ? t : t + cycle - into : into < light.Green ? t + light.Green - into : t;
    }

    private static double Into(double t, double cycle) => (t %= cycle) < 0 ? t + cycle : t;

    private Light? Find(int cell, double cycle)
    {
        if (cell >= Grid.CellCount || roads.Arterial[cell] == 0) return null;
        var table = _table;
        if (table is null || table.Version != roads.Version || table.Cycle != cycle)
            lock (_reckoning)
            {
                table = _table;
                if (table is null || table.Version != roads.Version || table.Cycle != cycle) _table = table = new(roads.Version, cycle, Reckon(cycle));
            }
        return table.Lights.TryGetValue(cell, out var light) ? light : null;
    }

    /// <summary>The road of each street with priority from its first junction to its last, and which way that leads.</summary>
    public List<(Dir4 Way, IReadOnlyList<int> Road)> Roads() => Streets().ConvertAll(s => (s.Axis == 0 ? Dir4.E : Dir4.S, (IReadOnlyList<int>)s.Road));

    private bool Has(int cell, int axis) => cell < Grid.CellCount && (roads.Arterial[cell] & 1 << axis) != 0 && roads.HasLights(cell);

    private Dictionary<int, Light> Reckon(double cycle)
    {
        var lights = new Dictionary<int, Light>();
        foreach (var street in Streets().OrderByDescending(s => s.Junctions.Count).ThenBy(s => s.Axis).ThenBy(s => s.Junctions[0])) Set(street, lights, cycle);
        return lights;
    }

    private List<Street> Streets()
    {
        List<Street> streets = [];
        for (var axis = 0; axis < 2; axis++)
        {
            var (way, taken) = (axis == 0 ? (int)Dir4.E : (int)Dir4.S, new HashSet<int>());
            // cells count from the north-west, so the first one met of a street is where it begins
            for (var cell = 0; cell < Grid.CellCount; cell++)
            {
                if (!Has(cell, axis) || !taken.Add(cell)) continue;
                var street = new Street(axis, [cell], [cell], [], []);
                while (Onward(street.Road, axis, way) is var (next, there, back))
                {
                    taken.Add(next);
                    street.Junctions.Add(next);
                    street.There.Add(there);
                    street.Back.Add(back);
                }
                streets.Add(street);
            }
        }
        return streets;
    }

    /// <summary>Goes on along a road to the next junction where it has priority, if it runs straight on that far: the seconds there and back.</summary>
    private (int Cell, double There, double Back)? Onward(List<int> road, int axis, int way)
    {
        double there = 0, back = 0;
        var (cell, passed) = (road[^1], new List<int>());
        for (var n = 0; n < Grid.Size; n++)
        {
            var next = roads.Neighbor(cell, way);
            if (next < 0) return null;
            there += Seconds(RoadNetwork.LinkId(cell, way));
            back += Seconds(RoadNetwork.LinkId(next, (way + 2) & 3));
            if (double.IsInfinity(there) && double.IsInfinity(back)) return null;
            passed.Add(cell = next);
            if (!Has(cell, axis)) continue;
            road.AddRange(passed);
            return (cell, there, back);
        }
        return null;
    }

    private double Seconds(int link) => roads.LinkExists(link) ? RoadNetwork.LinkLength / roads.SpeedLimit(link) : double.PositiveInfinity;

    /// <summary>Lets the greens along a street follow on one another. Where it crosses one that was done before, that one's light stands.</summary>
    private void Set(Street street, Dictionary<int, Light> lights, double cycle)
    {
        var count = street.Junctions.Count;
        // per junction: when this street gets green, for how long, and whether that is settled
        var (starts, greens, settled) = (new double[count], new double[count], new bool[count]);
        double at = 0;
        for (var i = 0; i < count; i++)
        {
            if (i > 0) at += double.IsInfinity(street.There[i - 1]) ? street.Back[i - 1] : street.There[i - 1];
            var cell = street.Junctions[i];
            greens[i] = roads.Arterial[cell] == 3 && Has(cell, 1 - street.Axis) ? cycle / 2 : cycle * Share;
            settled[i] = lights.TryGetValue(cell, out var light);
            starts[i] = settled[i] ? Into(light.Start + (street.Axis == 0 ? 0 : light.Green), cycle) : Into(at, cycle);
        }
        for (var round = 0; round < Rounds; round++)
        for (var i = 0; i < count; i++)
        {
            if (settled[i]) continue;
            var (best, least) = (0.0, double.PositiveInfinity);
            for (var k = 0; k < Moments; k++)
            {
                starts[i] = k * cycle / Moments;
                var waits = Waits(street, starts, greens, i, cycle);
                if (waits < least - 1e-6) (best, least) = (starts[i], waits);
            }
            starts[i] = best;
        }
        for (var i = 0; i < count; i++)
            if (!settled[i])
                lights[street.Junctions[i]] = street.Axis == 0 ? new(starts[i], greens[i]) : new(Into(starts[i] + greens[i], cycle), cycle - greens[i]);
    }

    /// <summary>Seconds that those who pass a junction wait, there and at the ones around it, both ways and whenever they set off.</summary>
    private static double Waits(Street street, double[] starts, double[] greens, int at, double cycle)
    {
        int first = Math.Max(0, at - Around), last = Math.Min(starts.Length - 1, at + Around);
        double waits = 0;
        for (var k = 0; k < Moments; k++)
        {
            double off = k * cycle / Moments, now = off;
            for (var i = first; i <= last; i++)
            {
                Pass(i);
                if (i < last) Drive(street.There[i]);
            }
            now = off;
            for (var i = last; i >= first; i--)
            {
                Pass(i);
                if (i > first) Drive(street.Back[i - 1]);
            }

            void Pass(int i)
            {
                var into = Into(now - starts[i], cycle);
                if (into < greens[i]) return;
                waits += cycle - into + PullAway;
                now += cycle - into + PullAway;
            }

            // where the road is one-way against them they begin anew
            void Drive(double seconds) => now = double.IsInfinity(seconds) ? off : now + seconds;
        }
        return waits;
    }
}
