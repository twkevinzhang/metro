namespace OpenCity.Sim;

/// <summary>What the player has set each cell aside for.</summary>
public sealed class ZoneMap
{
    public ZoneType[] Zones { get; } = new ZoneType[Grid.CellCount];
    /// <summary>Commercial land for corner shops rather than malls.</summary>
    public bool[] Low { get; } = new bool[Grid.CellCount];
    /// <summary>Kind of industry each industrial cell is prepared for; None elsewhere.</summary>
    public IndustryKind[] Industry { get; } = new IndustryKind[Grid.CellCount];

    public void Clear(int cell) => (Zones[cell], Low[cell], Industry[cell]) = (ZoneType.None, false, IndustryKind.None);

    /// <summary>Zones a cell. Painting plain industry is the free path old callers use: it means factories, and leaves prepared land as it is.</summary>
    public void Paint(int cell, ZoneType zone, bool low)
    {
        Zones[cell] = zone;
        Low[cell] = low && zone == ZoneType.Commercial;
        Industry[cell] = zone != ZoneType.Industrial ? IndustryKind.None : Industry[cell] != IndustryKind.None ? Industry[cell] : IndustryKind.Manufacturing;
    }

    /// <summary>Prepares a cell for one kind of industry.</summary>
    public void Prepare(int cell, IndustryKind kind) => (Zones[cell], Low[cell], Industry[cell]) = (ZoneType.Industrial, false, kind);

    /// <summary>Takes over a saved map. One from before there were corner shops has malls only, one from when homes came in two densities has flats only, one from before industry had kinds is all factories.</summary>
    public void Restore(byte[] zones, byte[]? low, byte[]? industry)
    {
        if (low is not { Length: Grid.CellCount }) low = null;
        if (industry is not { Length: Grid.CellCount }) industry = null;
        for (var i = 0; i < Grid.CellCount; i++)
        {
            Zones[i] = (ZoneType)zones[i];
            Low[i] = low is not null && low[i] != 0 && Zones[i] == ZoneType.Commercial;
            Industry[i] = Zones[i] != ZoneType.Industrial ? IndustryKind.None
                : industry is not null && industry[i] is >= (byte)IndustryKind.Manufacturing and <= (byte)IndustryKind.Headquarters ? (IndustryKind)industry[i] : IndustryKind.Manufacturing;
        }
    }
}
