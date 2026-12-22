namespace OpenCity.Sim;

/// <summary>The garbage of a building.</summary>
public sealed class GarbageState
{
    /// <summary>Garbage units waiting for a truck.</summary>
    public int Garbage;
    public int LastCollectedDay;
    /// <summary>Uncollected for some days: bags pile up on the curb.</summary>
    public bool TrashPile;
    /// <summary>For a dump: units brought back today.</summary>
    public int CollectedToday;
}
