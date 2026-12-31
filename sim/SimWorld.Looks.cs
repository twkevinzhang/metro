namespace OpenCity.Sim;

/// <summary>
/// What the buildings of a block have in common to look at: the age they were built in and their main colour. The first building
/// of a block settles both, and whatever is built there later goes along. Nothing in the city depends on it.
/// </summary>
public static class Looks
{
    public const int Ages = 4, Tones = 4;
    /// <summary>Land that roads do not close off within this many cells goes by squares of this size instead.</summary>
    public const int Widest = 12;

    /// <summary>A new age begins with each milestone, until there is no other.</summary>
    /// <param name="reached">By stage, the day it was reached on, 0 for one still ahead.</param>
    public static int AgeOn(IEnumerable<int> reached, int day) => Math.Min(reached.Count(on => on > 0 && on <= day), Ages - 1);
    public static int Of(int age, int tone) => age * Tones + tone;
    public static int Age(int look) => Math.Max(look, 0) / Tones;
    public static int Tone(int look) => Math.Max(look, 0) % Tones;

    /// <summary>The main colour a building with this seed starts a block in.</summary>
    internal static int FirstTone(int seed) => (int)((uint)seed * 2654435761u >> 30);
}

public sealed partial class SimWorld
{
    /// <summary>The cells that roads and water close off together with this one; of open land, the part within a square around it.</summary>
    internal List<int> BlockAt(int cell)
    {
        var found = Flood(cell, _ => true, Looks.Widest);
        if (found.Count > 0) return found;
        var (at, wide) = (Grid.FromIndex(cell), Looks.Widest);
        return Flood(cell, c => c.X / wide == at.X / wide && c.Y / wide == at.Y / wide, wide);
    }

    /// <summary>Everything that can be reached without crossing a road; nothing if that is longer or wider than allowed.</summary>
    private List<int> Flood(int from, Func<Int2, bool> within, int widest)
    {
        List<int> found = [from];
        HashSet<int> seen = [from];
        var at = Grid.FromIndex(from);
        int x0 = at.X, x1 = at.X, y0 = at.Y, y1 = at.Y;
        for (var k = 0; k < found.Count; k++)
            for (var d = 0; d < 4; d++)
            {
                var n = Grid.Neighbor(found[k], d);
                if (n < 0 || Roads.Lanes[n] > 0 || Water[n]) continue;
                var c = Grid.FromIndex(n);
                if (!within(c) || !seen.Add(n)) continue;
                (x0, x1, y0, y1) = (Math.Min(x0, c.X), Math.Max(x1, c.X), Math.Min(y0, c.Y), Math.Max(y1, c.Y));
                if (x1 - x0 >= widest || y1 - y0 >= widest) return [];
                found.Add(n);
            }
        return found;
    }

    /// <summary>Has a new building look like its block, or start one if it is the first.</summary>
    /// <param name="day">The day of the calendar it was put up on, the first being 1.</param>
    private void Dress(Building b, int day)
    {
        Building? first = null;
        foreach (var i in BlockAt(Grid.Index(b.Cell)))
            if (BuildingAt[i] is >= 0 and var id && id != b.Id && Buildings[id] is { Look: >= 0 } other && (first is null || other.Id < first.Id)) first = other;
        b.Look = first?.Look ?? Looks.Of(Looks.AgeOn(Milestones.Reached, day), Looks.FirstTone(b.Seed));
    }

    /// <summary>
    /// Saves made before blocks had a look: numbers are given out as the city grows, so they tell roughly when each building came.
    /// Saves older than the milestones have reached none, so all that stands in them is of the first age.
    /// </summary>
    private void DressAll()
    {
        foreach (var b in Buildings)
            if (b is { Kind: BuildingKind.Zoned, Look: < 0 }) Dress(b, 1 + (int)((long)Clock.Day * b.Id / Math.Max(1, Buildings.Count - 1)));
    }
}
