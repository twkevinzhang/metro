namespace OpenCity.Sim;

/// <summary>Park visitors: people nearby walk in, the big parks also draw real car trips from homes in reach.</summary>
public sealed partial class SimWorld
{
    /// <summary>Vehicle owners at or below this value are park visitors (owner = base - trip id).</summary>
    internal const int VisitorOwnerBase = -800_000_000;
    private const int VisitorIdWrap = 100_000_000;
    private const int VisitFromMinute = 10 * 60, VisitToMinute = 20 * 60, WalkFromHour = 8, WalkHours = 12;

    /// <summary>All parks, refreshed by <see cref="RecomputeCivic"/>.</summary>
    private readonly List<int> _parks = [];
    /// <summary>Visitor cars on the road: trip id to (park, home, driving home).</summary>
    private readonly Dictionary<int, (int park, int home, bool back)> _visitorTrips = [];
    /// <summary>Visitors in a park who came by car, in the order they leave.</summary>
    private readonly Queue<(long leaveTick, int park, int home)> _visiting = new();
    private int _nextVisitorId;

    /// <summary>Visitor cars on the road, to a park or back home.</summary>
    public int VisitorCarsOut => _visitorTrips.Count;

    private void LeisureMinute(int minute, double now)
    {
        while (_visiting.Count > 0 && _visiting.Peek().leaveTick <= Clock.Tick)
        {
            var (_, parkId, homeId) = _visiting.Dequeue();
            if (Buildings.ElementAtOrDefault(parkId) is not { AccessCell: >= 0 } park || !Specs.IsPark(park.Kind)) continue;
            if (Buildings.ElementAtOrDefault(homeId) is not { Zone: ZoneType.Residential, AccessCell: >= 0 } home) continue;
            StartVisitorTrip(park.AccessCell, home.AccessCell, parkId, homeId, back: true, now);
        }
        if (_parks.Count == 0) return;
        var walk = minute % 60 == 0 && minute / 60 >= WalkFromHour && minute / 60 < WalkFromHour + WalkHours;
        var drive = minute >= VisitFromMinute && minute < VisitToMinute;
        if (!walk && !drive) return;
        foreach (var id in _parks)
        {
            if (Buildings.ElementAtOrDefault(id) is not { } park || !Specs.IsPark(park.Kind)) continue;
            if (walk)
            {
                // the day's walkers spread evenly over the hours, whole people only
                long share = (long)ResidentsInReach(park) * Specs.WalkInPermille(park.Kind);
                var k = minute / 60 - WalkFromHour;
                park.VisitorsToday += (int)(share * (k + 1) / (WalkHours * 1000) - share * k / (WalkHours * 1000));
            }
            var every = Specs.VisitorCarMinutes(park.Kind);
            if (!drive || every == 0 || park.AccessCell < 0 || (minute + id * 3) % every != 0) continue;
            if (HomeInReach(park) is { } home) StartVisitorTrip(home.AccessCell, park.AccessCell, id, home.Id, back: false, now);
        }
    }

    private void StartVisitorTrip(int from, int to, int park, int home, bool back, double now)
    {
        var trip = _nextVisitorId;
        _nextVisitorId = (_nextVisitorId + 1) % VisitorIdWrap;
        _visitorTrips[trip] = (park, home, back);
        Traffic.Spawn(from, to, VisitorOwnerBase - trip, KindVisitor, now);
    }

    private void OnVisitorArrive(int trip, bool failed)
    {
        if (!_visitorTrips.Remove(trip, out var t) || failed || t.back) return;
        if (Buildings.ElementAtOrDefault(t.park) is not { } park || !Specs.IsPark(park.Kind)) return;
        park.VisitorsToday++;
        _visiting.Enqueue((Clock.Tick + Specs.VisitMinutes * SimClock.TicksPerGameMinute, t.park, t.home));
    }

    private int ResidentsInReach(Building park) => ResidentsInReach(park, Specs.ParkRadius(park.Kind));

    private int ResidentsInReach(Building park, int radius)
    {
        var n = 0;
        for (var dy = -radius; dy < park.Size + radius; dy++)
        for (var dx = -radius; dx < park.Size + radius; dx++)
        {
            var c = new Int2(park.Cell.X + dx, park.Cell.Y + dy);
            if (Reach.Covers(park.Cell, park.Size, c, radius) && BuildingOn(c) is { Zone: ZoneType.Residential, Abandoned: false } home) n += home.Occupants;
        }
        return n;
    }

    /// <summary>A random lived-in home within the park's radius that can drive there.</summary>
    private Building? HomeInReach(Building park)
    {
        var radius = Specs.ParkRadius(park.Kind);
        var side = park.Size + 2 * radius;
        var comp = ComponentOf(park.AccessCell);
        var start = CivicRng.Next(side * side);
        for (var k = 0; k < side * side; k++)
        {
            var at = (start + k) % (side * side);
            var c = new Int2(park.Cell.X - radius + at % side, park.Cell.Y - radius + at / side);
            if (!Reach.Covers(park.Cell, park.Size, c, radius)) continue;
            if (BuildingOn(c) is { Zone: ZoneType.Residential, Abandoned: false, Occupants: > 0, AccessCell: >= 0 } home && ComponentOf(home.AccessCell) == comp)
                return home;
        }
        return null;
    }
}
