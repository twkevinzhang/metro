using OpenCity.Sim;

/// <summary>
/// What a demo city shows off besides getting by: the landmark of each stage it earns, events at its hall or park, and the
/// newer things a player may build. Looked after apart from the plan, and only with money to spare.
/// </summary>
internal sealed class Extras(Player p)
{
    /// <summary>What has to be left over on top of the price of anything here.</summary>
    private const long Spare = 60_000;
    private const int LookDays = 1;
    private readonly List<(string Name, Func<bool> Do)> _todo = [];
    private readonly Dictionary<string, int> _tried = [];
    private SimWorld W => p.W;
    /// <summary>No event is booked for this day or any after it.</summary>
    private int _quietFrom = int.MaxValue;

    public Extras QuietFrom(int day) { _quietFrom = day; return this; }

    public static Extras For(Player p)
    {
        var e = new Extras(p);
        p.Extras = e.Look;
        return e;
    }

    private void Look()
    {
        for (var i = 0; i < _todo.Count; i++)
        {
            var (name, act) = _todo[i];
            if (_tried.GetValueOrDefault(name, -LookDays) + LookDays > p.Day) continue;
            if (act()) { _todo.RemoveAt(i--); continue; }
        }
        Book();
    }

    private bool Affords(long cost) => W.Budget.Money >= cost + p.Reserve + Spare;

    /// <summary>A landmark outside the ground the town is planned on, as near its middle as there is open land by a street.</summary>
    public Extras Landmark(int stage, BuildingKind kind, Int2 middle, Func<Int2, bool> planned)
    {
        _todo.Add((kind.ToString(), () =>
        {
            if (!W.MayChoose(stage) || W.Budget.Money < Specs.UtilityCost(kind) + p.Reserve) return false;
            var size = Specs.Size(kind);
            var site = Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex)
                .Where(c => Clear(c, size, planned) && W.CanPlace(c, kind) && W.AccessFor(c, kind) >= 0 && (kind != BuildingKind.Airport || W.DirtiedByAirport(c).Count == 0))
                .OrderBy(c => c.ManhattanTo(middle)).ThenBy(Grid.Index).Cast<Int2?>().FirstOrDefault();
            if (site is not { } at || !W.PlaceUtility(at, kind))
            {
                _tried[kind.ToString()] = p.Day;
                p.Say($"no place for {kind} yet");
                return false;
            }
            p.Say($"{kind} at {at}");
            return true;
        }));
        return this;
    }

    /// <summary>A freight station has to stand at the edge of the map: a street is laid from the town up to the north edge.</summary>
    public Extras Freight(Int2 from)
    {
        _todo.Add((nameof(BuildingKind.FreightStation), () =>
        {
            const BuildingKind kind = BuildingKind.FreightStation;
            var end = new Int2(from.X, Specs.Size(kind));
            if (!W.MayChoose(2) || !Affords(Specs.UtilityCost(kind) + W.QuoteRoad(from, end, 4))) return false;
            _tried[kind.ToString()] = p.Day;
            if (!W.PlaceRoad(from, end, 4)) { p.Say($"no road to the edge: {W.WhyNoRoad(from, end, 4)}"); return false; }
            foreach (var x in new[] { from.X + 1, from.X - Specs.Size(kind) })
                if (W.CanPlace(new(x, 0), kind) && W.AccessFor(new(x, 0), kind) >= 0 && W.PlaceUtility(new(x, 0), kind)) { p.Say($"{kind} at {x},0"); return true; }
            p.Say($"no place for {kind} at the edge");
            return false;
        }));
        return this;
    }

    /// <summary>The second highway, from the east edge to where the main street ends.</summary>
    public Extras Highway(Int2 edge, Int2 end)
    {
        _todo.Add(("highway", () =>
        {
            if (!W.MayChooseLast || !Affords(W.QuoteHighway(edge, end))) return false;
            _tried["highway"] = p.Day;
            if (!W.PlaceHighway(edge, end)) { p.Say($"no highway: {W.WhyNoHighway(edge, end)}"); return false; }
            p.Say($"second highway from {edge} to {end}");
            return true;
        }));
        return this;
    }

    /// <summary>One small roundabout, on the first junction of the town that takes one.</summary>
    public Extras Roundabout(int people, Func<Int2, bool> town)
    {
        _todo.Add(("roundabout", () =>
        {
            if (W.Population < people || !Affords(20_000)) return false;
            _tried["roundabout"] = p.Day;
            foreach (var c in Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex).Where(town))
                if (W.WhyNoRoundabout(c, RoundaboutSize.Small) == Obstacle.None && W.PlaceRoundabout(c, RoundaboutSize.Small)) { p.Say($"roundabout at {c}"); return true; }
            return false;
        }));
        return this;
    }

    /// <summary>Buses that run in the rush hours only, on every line once there are lines.</summary>
    public Extras RushBuses(int people, int count)
    {
        _todo.Add(("rush buses", () =>
        {
            if (W.Population < people || W.Buses.Lines.Count < 2 || !Affords(0)) return false;
            foreach (var l in W.Buses.Lines) W.SetLineRushBuses(l.Id, count);
            p.Say($"{count} rush buses on each of {W.Buses.Lines.Count} lines");
            return true;
        }));
        return this;
    }

    /// <summary>
    /// A street by a station closed to cars, with a service point at one end for the lorries, and a footbridge over the main street.
    /// </summary>
    public Extras WalkingStreet(Func<bool> when, Int2 origin, int mainRow)
    {
        const int block = 5;
        _todo.Add(("walking street", () =>
        {
            if (!when() || !Affords(Specs.UtilityCost(BuildingKind.ServicePoint) + 10_000)) return false;
            _tried["walking street"] = p.Day;
            Int2[] stations = [.. W.Buildings.Where(b => b is { Kind: BuildingKind.MetroStation }).Select(b => b!.Cell)];
            var spots = from x in Enumerable.Range(0, 9)
                        from y in Enumerable.Range(0, 12)
                        from along in new[] { new Int2(1, 0), new Int2(0, 1) }
                        let corner = new Int2(origin.X + x * block, origin.Y + y * block)
                        let a = corner + along
                        let b = corner + new Int2(along.X * (block - 1), along.Y * (block - 1))
                        where Grid.InBounds(b) && W.Roads.Lanes[Grid.Index(a)] == 2 && W.Roads.Lanes[Grid.Index(b)] == 2 && stations.Any(s => s.ManhattanTo(a) <= 4)
                        let plan = W.PlanWalkway(a, b)
                        where plan.Why == Obstacle.None && plan.CutOff.Count == 0 && plan.OnFoot.Count >= 2
                        orderby plan.OnFoot.Count descending
                        select (a, b, along);
            foreach (var (a, b, along) in spots.ToList())
            {
                var ends = from end in new[] { a, b }
                           from side in new[] { new Int2(along.Y, along.X), new Int2(-along.Y, -along.X) }
                           let c = end + side
                           where Grid.InBounds(c) && !W.Roads.IsRoad(c) && W.BuildingOn(c) is null or { Kind: BuildingKind.Zoned }
                           orderby W.BuildingOn(c)?.Occupants ?? 0
                           select c;
                var corners = ends.ToList();
                if (corners.Count == 0 || !W.PlaceWalkway(a, b)) continue;
                var point = corners.Where(c => W.CanPlace(c, BuildingKind.ServicePoint)).Cast<Int2?>().FirstOrDefault();
                if (point is not { } at || !W.PlaceUtility(at, BuildingKind.ServicePoint))
                {
                    W.PlaceRoad(a, b, 2);
                    continue;
                }
                p.Say($"walking street {a} to {b}, service point {at}");
                var bridge = Enumerable.Range(origin.X, 45).Select(x => new Int2(x, mainRow))
                    .Where(c => W.WhyNoFootbridge(c) == Obstacle.None).OrderBy(c => c.ManhattanTo(a)).Cast<Int2?>().FirstOrDefault();
                if (bridge is { } over && W.ToggleFootbridge(over)) p.Say($"footbridge at {over}");
                return true;
            }
            return false;
        }));
        return this;
    }

    /// <summary>The next event the hall or park can hold, whenever none is booked: the largest there is money for.</summary>
    private void Book()
    {
        if (W.EventVenue is null || W.Budget.Money < p.Reserve + 2 * Spare) return;
        for (var day = W.Clock.Day + 1; day <= W.Clock.Day + 7 && day < _quietFrom; day++)
            foreach (var size in Enum.GetValues<EventSize>().Reverse())
                foreach (var kind in new[] { EventKind.Concert, EventKind.Sports })
                    if (W.CanBook(kind, size, day) == BookRefusal.None)
                    {
                        if (W.BookEvent(kind, size, day)) p.Say($"{size} {kind} booked for day {day}");
                        return;
                    }
    }

    private bool Clear(Int2 at, int size, Func<Int2, bool> planned)
    {
        for (var x = 0; x < size; x++)
            for (var y = 0; y < size; y++)
            {
                var c = new Int2(at.X + x, at.Y + y);
                if (!Grid.InBounds(c) || planned(c)) return false;
                var i = Grid.Index(c);
                if (W.BuildingAt[i] >= 0 || W.Zones[i] != ZoneType.None || W.Industry[i] != IndustryKind.None) return false;
            }
        return true;
    }
}
