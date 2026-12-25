namespace OpenCity.Sim;

/// <summary>Which buildings make way for a thing in hand, before it is built; hand-placed ones never do. Each goes by the same rule as the action it speaks for.</summary>
public sealed partial class SimWorld
{
    private HashSet<int> ZonedOn(IEnumerable<Int2> cells) =>
        cells.Select(BuildingOn).Where(b => b is { Kind: BuildingKind.Zoned }).Select(b => b!.Id).ToHashSet();

    /// <param name="moving">The building that is being moved there, if any.</param>
    public HashSet<int> DisplacedByLot(Int2 cell, BuildingKind kind, int moving = -1)
    {
        var gone = ZonedOn(Lot(cell, Specs.Size(kind)));
        gone.Remove(moving);
        return gone;
    }

    public HashSet<int> DisplacedByRoad(Int2 a, Int2 b, byte lanes) =>
        ZonedOn(Rect(a, b).Where(c => Roads.Lanes[Grid.Index(c)] != lanes && !Roads.Highway[Grid.Index(c)]));

    public HashSet<int> DisplacedByDeck(Int2 a, Int2 b) => ZonedOn(Rect(a, b));

    public HashSet<int> DisplacedByOneWay(Int2 a, Int2 b, bool raised) => a == b ? [] : ZonedOn(Rect(a, b).Where(c => !HasRoad(c, raised)));

    public HashSet<int> DisplacedByRamp(Ramp ramp) => ramp.Side ? [] : ZonedOn(ramp.Cells);

    public HashSet<int> DisplacedByInterchange(Int2 centre, InterchangeKind kind, bool across = false) => ZonedOn(Box(InterchangeFor(centre, kind, across)));

    public HashSet<int> DisplacedByRoundabout(Int2 centre, RoundaboutSize size) => ZonedOn(new Roundabout(centre, size).Cells);

    public HashSet<int> DisplacedByZone(Int2 a, Int2 b, ZoneType zone, bool low = false) =>
        Rect(a, b).Where(c => CanZone(c)).Select(BuildingOn).Where(on => on is not null && GivesWayTo(on, zone, low)).Select(on => on!.Id).ToHashSet();

    public HashSet<int> DisplacedByIndustry(Int2 a, Int2 b, IndustryKind kind) =>
        ZonedOn(Rect(a, b).Where(c => CanZone(c) && Industry[Grid.Index(c)] != kind));

    public HashSet<int> DisplacedByPaste(Int2 at, IReadOnlyList<ZoneCell> cells)
    {
        var gone = new HashSet<int>();
        foreach (var z in cells)
        {
            var c = at + z.Offset;
            if (!CanZone(c)) continue;
            gone.UnionWith(z.Industry != IndustryKind.None ? DisplacedByIndustry(c, c, z.Industry) : DisplacedByZone(c, c, z.Zone, z.Low));
        }
        return gone;
    }

    /// <summary>Another zone, or the other kind of shop: what stands there makes way for what was asked for.</summary>
    private static bool GivesWayTo(Building b, ZoneType zone, bool low) => b.Zone != zone || zone == ZoneType.Commercial && b.Low != low;
}
