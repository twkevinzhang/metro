namespace OpenCity.Sim;

/// <summary>Park visitors: people nearby walk in, the big parks also draw real car trips from homes in reach.</summary>
public sealed class Visitors
{
    private const int VisitorIdWrap = 100_000_000;
    private const int VisitFromMinute = 10 * 60, VisitToMinute = 20 * 60, WalkFromHour = 8, WalkHours = 12;

    private readonly CityMap _map;
    private readonly IReadOnlyList<CivicState?> _states;
    private readonly SimClock _clock;
    private readonly Random _rng;
    private readonly Action<ServiceOrder> _send;
    /// <summary>Visitor cars on the road: trip id to (park, home, driving home).</summary>
    private readonly Dictionary<int, (int park, int home, bool back)> _trips = [];
    /// <summary>Visitors in a park who came by car, in the order they leave.</summary>
    private readonly Queue<(long leaveTick, int park, int home)> _visiting = new();
    private int _nextId;

    internal Visitors(CityMap map, IReadOnlyList<CivicState?> states, SimClock clock, Random rng, Action<ServiceOrder> send)
    {
        _map = map;
        _states = states;
        _clock = clock;
        _rng = rng;
        _send = send;
    }

    /// <summary>Visitor cars on the road, to a park or back home.</summary>
    public int CarsOut => _trips.Count;

    /// <param name="parks">Parks by number, in the order they get their turn; those gone since are passed over.</param>
    /// <param name="closed">A park nobody walks or drives to today, or -1; whoever is inside still goes home.</param>
    internal void Minute(int minute, IReadOnlyList<int> parks, int closed = -1)
    {
        while (_visiting.Count > 0 && _visiting.Peek().leaveTick <= _clock.Tick)
        {
            var (_, parkId, homeId) = _visiting.Dequeue();
            if (_map.Find(parkId) is not { AccessCell: >= 0 } park || !CivicSpecs.IsPark(park.Kind)) continue;
            if (_map.Find(homeId) is not { Zone: ZoneType.Residential, AccessCell: >= 0 } home) continue;
            StartTrip(park.AccessCell, home.AccessCell, parkId, homeId, back: true);
        }
        if (parks.Count == 0) return;
        var walk = minute % 60 == 0 && minute / 60 >= WalkFromHour && minute / 60 < WalkFromHour + WalkHours;
        var drive = minute >= VisitFromMinute && minute < VisitToMinute && _clock.Weekday < CivicSpecs.WeekendFrom;
        if (!walk && !drive) return;
        foreach (var id in parks)
        {
            if (id == closed || _map.Find(id) is not { } park || !CivicSpecs.IsPark(park.Kind)) continue;
            if (walk)
            {
                // the day's walkers spread evenly over the hours, whole people only
                long share = (long)ResidentsInReach(park, CivicSpecs.ParkRadius(park.Kind)) * CivicSpecs.WalkInPermille(park.Kind);
                var k = minute / 60 - WalkFromHour;
                _states[id]!.VisitorsToday += (int)(share * (k + 1) / (WalkHours * 1000) - share * k / (WalkHours * 1000));
            }
            var every = CivicSpecs.VisitorCarMinutes(park.Kind);
            if (!drive || every == 0 || park.AccessCell < 0 || (minute + id * CivicSpecs.VisitorCarStagger) % every != 0) continue;
            if (HomeInReach(park) is { } home) StartTrip(home.AccessCell, park.AccessCell, id, home.Id, back: false);
        }
    }

    private void StartTrip(int from, int to, int park, int home, bool back)
    {
        var trip = _nextId;
        _nextId = (_nextId + 1) % VisitorIdWrap;
        _trips[trip] = (park, home, back);
        _send(new ServiceOrder.Go(new TripRequest(new(TripPurpose.Visitor, trip), VehicleKinds.Visitor, from, to)));
    }

    public void Arrived(int trip, bool failed)
    {
        if (!_trips.Remove(trip, out var t) || failed || t.back) return;
        if (_map.Find(t.park) is not { } park || !CivicSpecs.IsPark(park.Kind)) return;
        _states[t.park]!.VisitorsToday++;
        _visiting.Enqueue((_clock.Tick + CivicSpecs.VisitMinutes * SimClock.TicksPerGameMinute, t.park, t.home));
    }

    // ---- people on an outing of their own ----

    private CivicState? ParkState(int park) => _map.Find(park) is { } lot && CivicSpecs.IsPark(lot.Kind) ? _states[park] : null;

    /// <summary>Somebody is at the gate: lets them in while there is room. Whoever was let in has to <see cref="Leave"/>.</summary>
    public bool Admit(int park)
    {
        if (ParkState(park) is not { } state) return false;
        if (state.VisitorsNow >= CivicSpecs.ParkCapacity(_map.Find(park)!.Value.Kind))
        {
            state.TurnedAwayToday++;
            return false;
        }
        state.VisitorsNow++;
        state.VisitorsToday++;
        return true;
    }

    /// <summary>Somebody who was let in goes home. A park that is gone by then needs no telling.</summary>
    public void Leave(int park)
    {
        if (ParkState(park) is { VisitorsNow: > 0 } state) state.VisitorsNow--;
    }

    /// <summary>Somebody from next door strolls in: counted at the gate, but takes nobody's place.</summary>
    public void WalkIn(int park)
    {
        if (ParkState(park) is { } state) state.VisitorsToday++;
    }

    /// <summary>Closes a park's day; returns how many people came through its gate.</summary>
    public int CloseDay(int park)
    {
        var state = _states[park]!;
        state.VisitorsYesterday = state.VisitorsToday;
        state.VisitorsToday = 0;
        (state.TurnedAwayYesterday, state.TurnedAwayToday) = (state.TurnedAwayToday, 0);
        return state.VisitorsYesterday;
    }

    /// <summary>People who live within a radius of a lot.</summary>
    public int ResidentsInReach(in Lot lot, int radius)
    {
        var n = 0;
        for (var dy = -radius; dy < lot.Size + radius; dy++)
        for (var dx = -radius; dx < lot.Size + radius; dx++)
        {
            var c = new Int2(lot.Cell.X + dx, lot.Cell.Y + dy);
            if (Reach.Covers(lot.Cell, lot.Size, c, radius) && _map.On(c) is { Zone: ZoneType.Residential } home && !_map.Buildings.Abandoned(home.Id))
                n += _map.Buildings.Occupants(home.Id);
        }
        return n;
    }

    /// <summary>A random lived-in home within the park's radius that can drive there.</summary>
    private Lot? HomeInReach(in Lot park)
    {
        var radius = CivicSpecs.ParkRadius(park.Kind);
        var side = park.Size + 2 * radius;
        var comp = _map.ComponentOf(park.AccessCell);
        var start = _rng.Next(side * side);
        for (var k = 0; k < side * side; k++)
        {
            var at = (start + k) % (side * side);
            var c = new Int2(park.Cell.X - radius + at % side, park.Cell.Y - radius + at / side);
            if (!Reach.Covers(park.Cell, park.Size, c, radius)) continue;
            if (_map.On(c) is { Zone: ZoneType.Residential, AccessCell: >= 0 } home && _map.Alive(home.Id) && _map.ComponentOf(home.AccessCell) == comp)
                return home;
        }
        return null;
    }
}
