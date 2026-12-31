using OpenCity.Sim;

/// <summary>Where a player who plays a demo city builds car parks.</summary>
/// <param name="lots">Cells where one may be put.</param>
/// <param name="patience">Days on which a building may be short of spaces before anything is done; with none, more are built before the ones there are full.</param>
/// <param name="spare">Buildings that are to do without, for people can get there another way.</param>
internal sealed class CarParks(Player p, Func<IEnumerable<Int2>> lots, int patience = 0, Func<Building, bool>? spare = null)
{
    /// <summary>Fewer spaces than this are not worth a car park; and days until it shows what a new one has done.</summary>
    private const int WorthACarPark = 20, SpaceDays = 2, CarParksADay = 6;
    private const float NearlyFull = 0.9f;
    private readonly Dictionary<int, int> _spacesFor = [], _shortSince = [];
    private int _parkDay = -1, _parksToday;
    private SimWorld W => p.W;

    /// <summary>A car park wherever people are kept away for want of a space, and a second one where the first is nearly full; false while saving up for one.</summary>
    public bool Park()
    {
        if (_parkDay != p.Day) (_parkDay, _parksToday) = (p.Day, 0);
        ClearShutOff();
        while (_parksToday < CarParksADay)
        {
            var needs = new Dictionary<int, int>();
            foreach (var b in W.Buildings)
                if (b is { Abandoned: false } && W.SpacesShort(b.Id) is > 0 and var few)
                {
                    _shortSince.TryAdd(b.Id, p.Day);
                    if (!JustHelped(b.Id) && p.Day >= _shortSince[b.Id] + patience && spare?.Invoke(b) != true) needs[b.Id] = few;
                }
                else if (b is not null) _shortSince.Remove(b.Id);
            var garage = false;
            var site = Site(needs);
            if (site is not null) garage = site.Value.Spaces > Specs.CarParkSpaces;
            else if (patience == 0 && Full() is { } more) (site, garage) = (more.Site, more.Garage);
            if (site is not { } at) return true;
            var kind = garage ? BuildingKind.ParkingGarage : BuildingKind.CarPark;
            if (!p.Put(at.At.X, at.At.Y, kind)) return false;
            foreach (var id in at.Serves) _spacesFor[id] = p.Day;
            _parksToday++;
            p.Say($"{kind} at {at.At} for {at.Serves.Count} buildings{(at.Gone > 0 ? $", {at.Gone} people had to go" : "")}");
        }
        return true;
    }

    /// <summary>A ramp laid along the gate of a car park shuts it off: it comes down, for it only costs money from then on.</summary>
    private void ClearShutOff()
    {
        foreach (var lot in W.Buildings.Where(b => b is not null && Specs.IsCarPark(b.Kind) && b.AccessCell < 0).Select(b => b!).ToList())
            if (W.Budget.Money >= Specs.BulldozeCost + p.Reserve && W.Bulldoze(lot.Cell, lot.Cell, new Scope(Kinds: lot.Kind))) p.Say($"pulled down a {lot.Kind} at {lot.Cell} that nobody gets into any more");
    }

    private bool JustHelped(int building) => _spacesFor.TryGetValue(building, out var day) && p.Day < day + SpaceDays;

    private ((Int2 At, int Spaces, int Gone, HashSet<int> Serves) Site, bool Garage)? Full()
    {
        var lots = W.Buildings.Where(b => b is { Kind: BuildingKind.CarPark or BuildingKind.ParkingGarage }).Select(b => b!).ToList();
        var serves = lots.ToDictionary(l => l.Id, l => { var to = new HashSet<int>(); W.ServedBy(l.Id, to); return to; });
        foreach (var lot in lots)
        {
            var around = lots.Where(l => serves[l.Id].Overlaps(serves[lot.Id])).Select(l => W.ParkingOf(l.Id)).ToList();
            if (around.Sum(r => r.PeakYesterday) < around.Sum(r => r.Spaces) * NearlyFull || serves[lot.Id].Any(JustHelped)) continue;
            var staff = serves[lot.Id].Where(id => W.Buildings[id]!.Occupants > 0).ToDictionary(id => id, id => W.Buildings[id]!.Occupants);
            if (Site(staff) is { Gone: 0 } site) return (site, lot.Kind == BuildingKind.ParkingGarage);
        }
        return null;
    }

    /// <summary>The lot that serves most of what is needed: open land before any that somebody lives or works on, and next to the foot of a ramp rather than elsewhere.</summary>
    private (Int2 At, int Spaces, int Gone, HashSet<int> Serves)? Site(Dictionary<int, int> needs)
    {
        if (needs.Values.Sum() < WorthACarPark) return null;
        var doors = needs.Where(n => W.Buildings[n.Key]!.AccessCell >= 0).Select(n => (Door: Grid.FromIndex(W.Buildings[n.Key]!.AccessCell), Short: n.Value)).ToList();
        var feet = W.Roads.Ramps.Where(r => r.Down).Select(r => r.End).ToList();
        (Int2 At, int Spaces, int Gone, HashSet<int> Serves)? best = null;
        var most = (Open: false, Gain: 0f);
        foreach (var (at, door) in Open())
        {
            var near = doors.Where(d => d.Door.ManhattanTo(door) <= WalkingDistance.MaxCells).Sum(d => d.Short);
            if (near < WorthACarPark) continue;
            var there = new[] { at, new(at.X + 1, at.Y), new(at.X, at.Y + 1), new(at.X + 1, at.Y + 1) }.Select(c => W.BuildingAt[Grid.Index(c)]).Where(id => id >= 0).Distinct().ToList();
            var gone = there.Sum(id => W.Buildings[id]!.Occupants);
            var foot = feet.Any(f => f.ManhattanTo(door) <= 4) ? 1.15f : 1;
            float Gain(int spaces) => spaces * foot * W.Tuning.CarSeats - gone;
            // what a lot may be worth at most is known before anybody walks
            if (!Better(Gain(near))) continue;
            var serves = new HashSet<int>();
            W.ServedFrom(at, serves);
            var spaces = needs.Where(n => serves.Contains(n.Key)).Sum(n => n.Value);
            if (spaces < WorthACarPark || !Better(Gain(spaces))) continue;
            (best, most) = ((at, spaces, gone, serves), (there.Count == 0, Gain(spaces)));

            bool Better(float gain) => gain > 0 && (there.Count == 0 && !most.Open || (there.Count == 0) == most.Open && gain > most.Gain);
        }
        return best;
    }

    private IEnumerable<(Int2 At, Int2 Door)> Open() => lots().Where(c => W.CanPlace(c, BuildingKind.CarPark)).Select(c => (c, Road: W.AccessFor(c, BuildingKind.CarPark))).Where(x => x.Road >= 0).Select(x => (x.c, Grid.FromIndex(x.Road)));
}
