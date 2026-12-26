namespace OpenCity.Sim;

/// <summary>What dragging along a road would do to its lights: the junctions that change, along which axis (0 east to west, 1 north to south), and whether they get priority or lose it.</summary>
public sealed record ArterialPlan(IReadOnlyList<int> Junctions, int Axis, bool On, long Cost, Obstacle Why);

/// <summary>Streets with priority: their lights are green for longer and follow on one another, and whoever crosses waits for it.</summary>
public sealed partial class SimWorld
{
    /// <summary>Per junction.</summary>
    public const int ArterialCost = 500;

    /// <summary>
    /// What <see cref="SetArterial"/> would do from <paramref name="a"/> straight on to <paramref name="b"/>. It is taken away where the
    /// first cell has priority that way already, or all of them do.
    /// </summary>
    public ArterialPlan PlanArterial(Int2 a, Int2 b)
    {
        if (!Grid.InBounds(a) || !Grid.InBounds(b)) return new([], 0, true, 0, Obstacle.Edge);
        var axis = a == b ? ArterialAxis(Grid.Index(a)) : a.Y == b.Y ? 0 : 1;
        var lights = Rect(a, b).Select(Grid.Index).Where(Roads.HasLights).ToList();
        var on = !Has(Grid.Index(a)) && !(lights.Count > 0 && lights.TrueForAll(Has));
        var why = !Traffic.FixedSignals ? Obstacle.SignalsOff : lights.Count == 0 ? Obstacle.NoLights : Obstacle.None;
        lights.RemoveAll(i => Has(i) == on);
        return new(lights, axis, on, on ? ArterialCost * (long)lights.Count : 0, why);

        bool Has(int cell) => (Roads.Arterial[cell] & 1 << axis) != 0;
    }

    /// <summary>Which of the streets at a junction a single click is about: the one with priority, else the wider.</summary>
    private int ArterialAxis(int cell)
    {
        if (Roads.Arterial[cell] is > 0 and var priority) return (priority & 1) != 0 ? 0 : 1;
        return Widest(1) > Widest(0) ? 1 : 0;

        int Widest(int axis) => Math.Max(LanesAt(axis), LanesAt(axis + 2));
        int LanesAt(int dir) => Roads.Neighbor(cell, dir) is >= 0 and var beside ? Roads.Lanes[beside] : 0;
    }

    /// <summary>Gives a street priority at the lights from cell to cell, or takes it away. What was paid is not paid back.</summary>
    public bool SetArterial(Int2 a, Int2 b)
    {
        if (a.X != b.X && a.Y != b.Y || PlanArterial(a, b) is not { Why: Obstacle.None } plan)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        // a city in debt may still take it away
        if (plan.Cost > 0 && !Budget.TrySpend(plan.Cost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        foreach (var cell in plan.Junctions) Roads.SetArterial(cell, plan.Axis, plan.On);
        // no road came or went: whoever is under way goes on, in a time jump too
        Transit.Buses.BusLanesChanged();
        CityVersion++;
        Emit(SimEvent.Built);
        return true;
    }

    internal List<int>? CaptureArterials()
    {
        var saved = Enumerable.Range(0, Grid.CellCount).Where(i => Roads.Arterial[i] != 0).Select(i => i * 4 + Roads.Arterial[i]).ToList();
        return saved.Count > 0 ? saved : null;
    }

    /// <summary>Once all roads are there; what turns out to have no lights is forgotten with the next change of roads.</summary>
    private void RestoreArterials(List<int>? saved)
    {
        foreach (var k in saved ?? [])
            if (k >= 0 && k >> 2 < Grid.CellCount)
                for (var axis = 0; axis < 2; axis++)
                    if ((k & 1 << axis) != 0) Roads.SetArterial(k >> 2, axis, true);
    }
}
