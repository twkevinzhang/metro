namespace OpenCity.Sim;

/// <summary>Why a stop cannot be put on a line.</summary>
public enum LinkRefusal { None, OnThisLine, LinesFull, NoWay, NoLine }

/// <summary>What a line becomes with one more stop. For the first stop of a new line that is just the stop.</summary>
/// <param name="Stops">Cells in the order they are called at.</param>
/// <param name="Works">What it takes, apart from the stop itself.</param>
public sealed record StopPlan(LinkRefusal Why, IReadOnlyList<int> Stops, bool Loop, MetroWorks Works)
{
    internal static StopPlan No(LinkRefusal why) => new(why, [], false, new(0, 0, 0));
}

/// <summary>Where a stop goes on a line that is there already. Stops are the cells they stand on.</summary>
public static class StopOrder
{
    /// <summary>
    /// The line with one more stop, or null when it calls there already. A stop on the way goes between the two it lies between; any
    /// other goes on from the nearer end; where there is no end to go on from, it goes where it makes the line longest by the least.
    /// Reaching one of the ends of a line of three stops or more closes it to a loop.
    /// </summary>
    /// <param name="hop">After which of the stops the line passes the new one on its way, or -1.</param>
    /// <param name="goesOn">Whether the line may be drawn on from its first and its last stop.</param>
    public static (List<int> Stops, bool Loop)? With(IReadOnlyList<int> stops, bool loop, int stop, int hop, (bool First, bool Last) goesOn)
    {
        var all = stops.ToList();
        if (all.IndexOf(stop) is >= 0 and var at)
            return !loop && all.Count > 2 && goesOn is { First: true, Last: true } && (at == 0 || at == all.Count - 1) ? (all, true) : null;
        if (hop >= 0) all.Insert(hop + 1, stop);
        else if (loop || goesOn is { First: false, Last: false })
        {
            var best = Enumerable.Range(0, loop ? all.Count : all.Count - 1).MinBy(i => Detour(all[i], all[(i + 1) % all.Count]));
            all.Insert(best + 1, stop);
        }
        else if (!goesOn.Last || goesOn.First && Far(all[0], stop) < Far(all[^1], stop)) all.Insert(0, stop);
        else all.Add(stop);
        return (all, loop);

        int Detour(int a, int b) => Far(a, stop) + Far(stop, b) - Far(a, b);
    }

    internal static int Far(int a, int b) => Grid.FromIndex(a).ManhattanTo(Grid.FromIndex(b));

    /// <summary>The pairs of stops a line runs between.</summary>
    internal static IEnumerable<(int A, int B)> Hops(IReadOnlyList<int> stops, bool loop)
    {
        for (var i = 0; i + 1 < stops.Count || loop && i < stops.Count; i++) yield return (stops[i], stops[(i + 1) % stops.Count]);
    }
}
