namespace OpenCity.Sim;

/// <summary>Fixed lights: every junction keeps to a round of its own, and each street has half of it green.</summary>
public static class SignalTimetable
{
    /// <summary>Whether the street running in this direction has green; junctions start their rounds apart.</summary>
    public static bool GreenAt(int cell, int dir, double now, double cycle) => (dir & 1) == GreenAxis(cell, now, cycle);

    /// <summary>The first moment from <paramref name="t"/> on when the street running in this direction has green.</summary>
    public static double NextGreen(int cell, int dir, double t, double cycle)
    {
        var into = (t + Offset(cell, cycle) - (dir & 1) * cycle / 2) % cycle;
        if (into < 0) into += cycle;
        return into < cycle / 2 ? t : t + cycle - into;
    }

    /// <summary>0 while the east–west street has green, 1 while the north–south one has.</summary>
    public static int GreenAxis(int cell, double now, double cycle) => (now + Offset(cell, cycle)) % cycle < cycle / 2 ? 0 : 1;

    private static uint Offset(int cell, double cycle) => (uint)cell * 2654435761u % (uint)cycle;
}
