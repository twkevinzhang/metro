namespace OpenCity.Sim;

/// <summary>Where the cars of visitors go in a city where they need a space.</summary>
/// <param name="Comes">For a trip, the park and the road cell they come from: the cell to drive to, -1 when there is no space, and the one before the car park if it is one.</param>
/// <param name="Leaves">For the trip somebody came on, and the park: the same two cells to drive home from. The space is free again.</param>
public sealed record VisitorParking(Func<int, int, int, (int Cell, int Lot)> Comes, Func<int, int, (int Cell, int Lot)> Leaves);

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
    /// <summary>Visitors in a park who came by car, in the order they leave, and the trip they came on.</summary>
    private readonly Queue<(long leaveTick, int park, int home, int trip)> _visiting = new();
    private readonly VisitorParking? _parking;
    private int _nextId;

    internal Visitors(CityMap map, IReadOnlyList<CivicState?> states, SimClock clock, Random rng, Action<ServiceOrder> send, VisitorParking? parking = null)
    {
        _map = map;
        _states = states;
        _clock = clock;
        _rng = rng;
        _send = send;
        _parking = parking;
    }

    /// <summary>Visitor cars on the road, to a park or back home.</summary>
    public int CarsOut => _trips.Count;

    /// <param name="parks">Parks by number, in the order they get their turn; those gone since are passed over.</param>
    /// <param name="closed">A park nobody walks or drives to today, or -1; whoever is inside still goes home.</param>
    internal void Minute(int minute, IReadOnlyList<int> parks, int closed = -1)
    {
        while (_visiting.Count > 0 && _visiting.Peek().leaveTick <= _clock.Tick)
        {
            var (_, parkId, homeId, came) = _visiting.Dequeue();
            var car = _parking?.Leaves(came, parkId);
            if (_map.Find(parkId) is not { AccessCell: >= 0 } park || !CivicSpecs.IsPark(park.Kind)) continue;
            if (_map.Find(homeId) is not { Zone: ZoneType.Residential, AccessCell: >= 0 } home) continue;
            StartTrip(car is { Cell: >= 0 and var cell } ? cell : park.AccessCell, home.AccessCell, parkId, homeId, back: true, car is { Cell: >= 0, Lot: var at } ? at : parkId);
        }
        if (parks.Count == 0) return;
        var walk = minute % 60 == 0 && minute / 60 >= WalkFromHour && minute / 60 < WalkFromHour + WalkHours;
        var drive = minute >= VisitFromMinute && minute < VisitToMinute && _clock.Weekday < CivicSpecs.WeekendFrom;
        if (!walk && !drive) return;
        foreach (var id in parks)
        {
            if (id == closed || _map.Find(id) is not { } park || !CivicSpecs.IsPark(park.Kind) || !_map.Buildings.HasUtilities(id)) continue;
            if (walk)
            {
                // the day's walkers spread evenly over the hours, whole people only
                long share = (long)ResidentsInReach(park) * CivicSpecs.WalkInPermille(park.Kind);
                var k = minute / 60 - WalkFromHour;
                _states[id]!.VisitorsToday += (int)(share * (k + 1) / (WalkHours * 1000) - share * k / (WalkHours * 1000));
            }
            var every = CivicSpecs.VisitorCarMinutes(park.Kind);
            if (!drive || every == 0 || park.AccessCell < 0 || (minute + id * CivicSpecs.VisitorCarStagger) % every != 0) continue;
            if (HomeInReach(park) is { } home) StartTrip(home.AccessCell, park.AccessCell, id, home.Id, back: false);
        }
    }

    /// <param name="lot">Where their car is, when they leave: the park itself or a car park near it.</param>
    private void StartTrip(int from, int to, int park, int home, bool back, int lot = -1)
    {
        var trip = _nextId;
        if (!back && _parking is not null)
        {
            (to, lot) = _parking.Comes(trip, park, home);
            if (to < 0) return;
        }
        else if (!back) lot = park;
        _nextId = (_nextId + 1) % VisitorIdWrap;
        _trips[trip] = (park, home, back);
        _send(new ServiceOrder.Go(new TripRequest(new(TripPurpose.Visitor, trip), VehicleKinds.Visitor, from, to, FromLot: back ? lot : home, ToLot: back ? home : lot)));
    }

    public void Arrived(int trip, bool failed)
    {
        if (!_trips.Remove(trip, out var t) || t.back) return;
        if (failed || _map.Find(t.park) is not { } park || !CivicSpecs.IsPark(park.Kind))
        {
            _parking?.Leaves(trip, t.park);
            return;
        }
        _states[t.park]!.VisitorsToday++;
        _visiting.Enqueue((_clock.Tick + CivicSpecs.VisitMinutes * SimClock.TicksPerGameMinute, t.park, t.home, trip));
    }

    // ---- people on an outing of their own ----

    private CivicState? ParkState(int park) => _map.Find(park) is { } lot && CivicSpecs.IsPark(lot.Kind) ? _states[park] : null;

    /// <summary>Somebody is at the gate: lets them in while there is room. Whoever was let in has to <see cref="Leave"/>.</summary>
    public bool Admit(int park)
    {
        if (ParkState(park) is not { } state || !_map.Buildings.HasUtilities(park)) return false;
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

    /// <summary>People who live in reach of a park.</summary>
    public int ResidentsInReach(in Lot lot)
    {
        var radius = CivicSpecs.ParkRadius(lot.Kind);
        var n = 0;
        for (var dy = -radius; dy < lot.Size + radius; dy++)
        for (var dx = -radius; dx < lot.Size + radius; dx++)
        {
            var c = new Int2(lot.Cell.X + dx, lot.Cell.Y + dy);
            if (CivicSpecs.ParkCovers(lot.Kind, lot.Cell, lot.Size, c) && _map.On(c) is { Zone: ZoneType.Residential } home && !_map.Buildings.Abandoned(home.Id))
                n += _map.Buildings.Occupants(home.Id);
        }
        return n;
    }

    /// <summary>A random lived-in home within the park's radius that can drive there.</summary>
    private Lot? HomeInReach(in Lot park)
    {
        var radius = CivicSpecs.ParkRadius(park.Kind);
        var side = park.Size + 2 * radius;
        var start = _rng.Next(side * side);
        for (var k = 0; k < side * side; k++)
        {
            var at = (start + k) % (side * side);
            var c = new Int2(park.Cell.X - radius + at % side, park.Cell.Y - radius + at / side);
            if (!Reach.Covers(park.Cell, park.Size, c, radius)) continue;
            if (_map.On(c) is { Zone: ZoneType.Residential, AccessCell: >= 0 } home && _map.Alive(home.Id) && _map.Meet(home, park))
                return home;
        }
        return null;
    }
}
