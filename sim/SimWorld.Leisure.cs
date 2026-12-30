namespace OpenCity.Sim;

/// <summary>Park visitors, by the names the rest of the city knows them by; <see cref="Visitors"/> does the work.</summary>
public sealed partial class SimWorld
{
    /// <summary>Visitor cars on the road, to a park or back home.</summary>
    public int VisitorCarsOut => _civic.Visitors.CarsOut;

    private void LeisureMinute(int minute) => _civic.VisitorsMinute(minute, Bookings.On(Clock.Day) is { } today ? today.Venue : -1);

    /// <summary>Whether a park is given over to an event today: nobody else gets in, and nobody is sent there.</summary>
    internal bool HoldsEvent(int park) => Bookings.On(Clock.Day) is { } today && today.Venue == park;

    private void OnVisitorArrive(int trip, bool failed) => _civic.Visitors.Arrived(trip, failed);

    /// <summary>Closes a park's day; returns what its visitors paid at the gate.</summary>
    private long CloseParkDay(Building park)
    {
        long visitors = _civic.Visitors.CloseDay(park.Id);
        return park.Kind == BuildingKind.AmusementPark ? visitors * Specs.AmusementTicket : 0;
    }

    // ---- outings of their own ----

    private int[] _wentOut = [];
    /// <summary>Just loaded: who got out earlier today was not kept, so this day's end says nothing about anybody.</summary>
    private bool _outingsUnknown;

    /// <summary>Share of everybody who got to a mall or a park over the last full day, or has a park next door; 1 before the first midnight.</summary>
    public float OutShare { get; private set; } = 1;

    /// <summary>The parks people can travel to: those on a street. In the order they are asked for room when one is full.</summary>
    private readonly List<int> _outingParks = [];

    /// <inheritdoc cref="ResidentLife.PlanOutings"/>
    private void PlanOutings(int fromMinute = 0)
    {
        _outingParks.Clear();
        foreach (var id in _civic.Coverage.Parks)
            if (Buildings[id] is { AccessCell: >= 0 } && !HoldsEvent(id)) _outingParks.Add(id);
        // everybody in a block takes as long to the parks
        var known = new Dictionary<(int Block, bool CarFree), float[]>();
        Life.PlanOutings(_outingParks, Nearness, fromMinute);

        float[] Nearness(int home, bool carFree)
        {
            var door = CellOf(home);
            carFree &= !NeedsParking;
            var from = (door < 0 ? -1 : BlockOf(door), carFree);
            if (known.TryGetValue(from, out var near)) return near;
            near = new float[_outingParks.Count];
            for (var i = 0; door >= 0 && i < near.Length; i++) near[i] = ParkNearness(from.Item1, _outingParks[i], carFree);
            return known[from] = near;
        }
    }

    private float ParkNearness(int homeBlock, int park, bool carFree) =>
        Buildings[park] is { AccessCell: >= 0 and var door } ? ShopSpecs.Nearness(ShopMinutes(homeBlock, BlockOf(door), carFree)) : 0;

    private bool IsParkWithRoom(int id) => id >= 0 && id < Buildings.Count && Buildings[id] is { } b && Specs.IsPark(b.Kind) && b.VisitorsNow < Specs.ParkCapacity(b.Kind) && !HoldsEvent(id);

    /// <summary>
    /// Somebody would like to go to a park. One they live beside they stroll into, and are back before anybody notices. Otherwise they set out
    /// for it, or for the next one in reach when it is full right now; with all of them full they stay in.
    /// </summary>
    private void SendToPark(WantsToVisit who)
    {
        if (Buildings[who.Home] is not { } home || who.Park >= Buildings.Count || Buildings[who.Park] is not { } park || !Specs.IsPark(park.Kind)) return;
        if (!HoldsEvent(park.Id) && Reach.Covers(park.Cell, park.Size, home.Cell, Specs.ParkRadius(park.Kind)))
        {
            _civic.Visitors.WalkIn(park.Id);
            Life.WentOut(who.Resident);
            return;
        }
        var door = CellOf(who.Home);
        if (door < 0) return;
        var after = Math.Max(0, _outingParks.IndexOf(who.Park));
        for (var i = 0; i < _outingParks.Count; i++)
        {
            var other = _outingParks[(after + i) % _outingParks.Count];
            if (!IsParkWithRoom(other) || ParkNearness(BlockOf(door), other, who.CarFree && !NeedsParking) <= 0) continue;
            if (NeedsParking && !GetsTo(who.Resident, who.Home, other, KindVisitor))
            {
                if (other == who.Park) KeptAway(who.Resident, who.Home, other);
                continue;
            }
            Life.GoToPark(who.Resident, other);
            return;
        }
    }

    /// <summary>At the gate: in while there is room, home again otherwise.</summary>
    private void ArriveAtPark(ReachedPark visit)
    {
        if (!HoldsEvent(visit.Park) && _civic.Visitors.Admit(visit.Park)) Life.StayAtPark(visit.Resident);
        else Life.LeavePark(visit.Resident);
    }
}
