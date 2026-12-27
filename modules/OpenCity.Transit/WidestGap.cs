namespace OpenCity.Sim;

/// <summary>
/// Where one more vehicle does a running line the most good, and which one it can best do without. Every vehicle is told by its moment in the round: the seconds the round
/// takes to the stop it is heading to, less the seconds until it gets there. Two vehicles stay as far apart as these moments are.
/// </summary>
internal static class WidestGap
{
    /// <summary>Gaps of at least this share of the widest one count as wide as that; the people waiting decide between them.</summary>
    private const double Alike = 0.8;

    /// <param name="joining">The moment the new vehicle would run at if it joined at each stop of the route; NaN where it cannot.</param>
    /// <param name="waiting">Who waits for the line at each stop of the route.</param>
    /// <param name="running">The moments of the vehicles on the line.</param>
    /// <param name="round">Seconds for one round.</param>
    /// <returns>The route index to join at, or -1 when it can join nowhere.</returns>
    public static int Find(ReadOnlySpan<double> joining, ReadOnlySpan<int> waiting, List<double> running, double round)
    {
        Span<double> gaps = stackalloc double[joining.Length];
        var widest = -1.0;
        for (var i = 0; i < joining.Length; i++)
        {
            gaps[i] = double.IsNaN(joining[i]) ? -1 : round;
            if (gaps[i] < 0) continue;
            foreach (var other in running)
            {
                var ahead = Math.Abs(joining[i] - other) % round;
                gaps[i] = Math.Min(gaps[i], Math.Min(ahead, round - ahead));
            }
            widest = Math.Max(widest, gaps[i]);
        }
        var best = -1;
        for (var i = 0; i < joining.Length; i++)
            if (gaps[i] >= 0 && gaps[i] >= widest * Alike && (best < 0 || (waiting[i], gaps[i]).CompareTo((waiting[best], gaps[best])) > 0)) best = i;
        return best;
    }

    /// <summary>Which of the vehicles leaves the narrowest gap when it goes; the first of those that do equally well.</summary>
    public static int Spare(List<double> running, double round)
    {
        var (best, least) = (-1, double.PositiveInfinity);
        for (var i = 0; i < running.Count; i++)
        {
            double ahead = round, behind = round;
            for (var j = 0; j < running.Count; j++)
            {
                if (j == i) continue;
                ahead = Math.Min(ahead, After(running[j] - running[i]));
                behind = Math.Min(behind, After(running[i] - running[j]));
            }
            if (ahead + behind < least) (best, least) = (i, ahead + behind);
        }
        return best;

        double After(double seconds) => (seconds % round + round) % round;
    }
}
