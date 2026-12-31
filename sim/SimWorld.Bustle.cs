namespace OpenCity.Sim;

/// <summary>How busy each place was over the last 24 hours, counted afresh on the hour; the count at midnight is that of the day alone.</summary>
public sealed partial class SimWorld
{
    private readonly Bustle _bustle = new();

    /// <summary>People who came to work, to shop or to the night market around a cell over the last 24 hours, those from outside the map included.</summary>
    public int BustleAt(Int2 cell) => Grid.InBounds(cell) ? _bustle.Around(Grid.Index(cell)) : 0;

    /// <summary>Whether a tenth of the homes or more would grow if only more people came by; asked once for every count.</summary>
    private bool ManyHomesTooQuiet => _tooQuiet ??= Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Abandoned: false, Zone: ZoneType.Residential }) is > 0 and var homes
        && Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Abandoned: false, Zone: ZoneType.Residential } && UpgradeNeeds(b) == UpgradeNeed.Bustle) * 10 >= homes;
    private bool? _tooQuiet;

    private void CountBustle()
    {
        _tooQuiet = null;
        _bustle.Clear();
        foreach (var b in Buildings)
            if (b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone != ZoneType.Residential || b is { Kind: BuildingKind.NightMarket }) _bustle.Add(b.Cell, b.LastDay.Came, b.Size);
    }
}
