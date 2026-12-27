namespace OpenCity.Sim;

/// <summary>
/// Events: what may be booked, and getting the people of one there and back. Who comes when is up to <see cref="Crowd"/>;
/// its guests travel like everybody else, by car or by whatever ride is quicker.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>A guest's trip goes by a number below zero, which no resident's ever is: the guest, the day of the event and whether they are on the way home. Shoppers from outside have numbers beyond these, see <see cref="OutsiderToken"/>.</summary>
    private const int GuestBits = 21, GuestDays = 64, GuestGoingHome = 1 << 28;

    /// <summary>The events booked and held.</summary>
    public EventBook Bookings { get; } = new();
    /// <summary>The people of the event under way.</summary>
    public Crowd Crowd { get; }

    /// <summary>Guests of today's event who have set off for home.</summary>
    public int GuestsSentHome { get; private set; }

    /// <summary>
    /// The road cell at each of today's venues, as it was at midnight. Guests come and go by it, whatever becomes of the building:
    /// one pulled down leaves latecomers standing in the street there, and its number may by then be another building's.
    /// </summary>
    private readonly Dictionary<int, int> _venueDoors = [];

    private int DoorOf(int venue) => _venueDoors.GetValueOrDefault(venue, -1);

    private void OpenVenues(in Booking b)
    {
        _venueDoors.Clear();
        if (b.Kind == EventKind.Election)
            foreach (var school in EventVenues(b.Kind)) _venueDoors[school.Id] = school.AccessCell;
        else if (b.Venue >= 0 && b.Venue < Buildings.Count && Buildings[b.Venue] is { } venue) _venueDoors[b.Venue] = venue.AccessCell;
    }

    private Crowd NewCrowd() => new(Clock, Residents.CarFreePercent, OnEvent);

    /// <summary>The buildings an event of this kind can be held at: of the right kind, and on a road.</summary>
    public IEnumerable<Building> EventVenues(EventKind kind)
    {
        var wanted = EventSpecs.Venue(kind);
        foreach (var b in Buildings)
            if (b is { AccessCell: >= 0 } && b.Kind == wanted) yield return b;
    }

    /// <summary>Whether this event can be booked now; if not, the first thing that stands in the way.</summary>
    public BookRefusal CanBook(in Booking b) => Bookings.Check(b, Clock.Day, Budget.Money, VenueFits(b));

    private bool VenueFits(in Booking b) => b.Kind == EventKind.Election ? EventVenues(b.Kind).Any()
        : b.Venue >= 0 && b.Venue < Buildings.Count && Buildings[b.Venue] is { AccessCell: >= 0 } venue && venue.Kind == EventSpecs.Venue(b.Kind);

    /// <summary>Books an event and pays for it. An election has neither a size nor a place of its own.</summary>
    public bool BookEvent(EventKind kind, EventSize size, int venue, int day)
    {
        var b = kind == EventKind.Election ? new Booking(kind, EventSize.Small, -1, day) : new Booking(kind, size, venue, day);
        var why = CanBook(b);
        if (why != BookRefusal.None)
        {
            Emit(why == BookRefusal.NoMoney ? SimEvent.NotEnoughMoney : SimEvent.Invalid);
            return false;
        }
        Budget.Money -= Bookings.Book(b);
        Emit(SimEvent.EventBooked);
        return true;
    }

    /// <summary>Midnight: yesterday's event goes into the books, and today's people are told when to set out.</summary>
    /// <param name="trade">What it had shops and malls pay on top.</param>
    private void EventsDaily(long trade)
    {
        if (Crowd.Running is not null)
        {
            Bookings.Close(Crowd.Close() with { Trade = trade });
            Emit(SimEvent.EventOver);
        }
        GuestsSentHome = 0;
        _venueDoors.Clear();
        if (Bookings.On(Clock.Day) is not { } today) return;
        OpenVenues(today);
        Crowd.Open(today, GuestHomes(today));
    }

    /// <summary>Every lived-in home, and where its people would go: to the venue, or on election day to the nearest school they can get to.</summary>
    private List<HomeGuests> GuestHomes(in Booking b)
    {
        var homes = new List<HomeGuests>();
        List<Building>? schools = b.Kind == EventKind.Election ? [.. EventVenues(b.Kind)] : null;
        foreach (var h in Buildings)
        {
            if (h is not { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false, Occupants: > 0 }) continue;
            if (schools is null)
            {
                homes.Add(new(h.Id, h.Occupants, h.AccessCell >= 0 ? b.Venue : -1, Walks: false));
                continue;
            }
            // whoever lives in reach of a school walks to the nearest one; the others drive to the nearest one their street leads to
            var walks = ElementaryNear(h.Cell);
            Building? nearest = null;
            foreach (var s in schools)
            {
                if (!walks && (h.AccessCell < 0 || _components.Of(h.AccessCell) != _components.Of(s.AccessCell))) continue;
                if (nearest is null || h.Cell.ManhattanTo(s.Cell) < h.Cell.ManhattanTo(nearest.Cell)) nearest = s;
            }
            homes.Add(new(h.Id, h.Occupants, nearest?.Id ?? -1, walks));
        }
        return homes;
    }

    private void OnEvent(EventEvent e)
    {
        switch (e)
        {
            case Paid paid: Budget.TakeEvent(paid.Amount); break;
            case LatecomersTurnBack: TurnBackLatecomers(); break;
            case GuestSetsOut g: SendGuest(GuestToken(g.Guest, home: false), HomeDoor(g.Home), DoorOf(g.Venue), g.CarFree); break;
            case GuestGoesHome g:
                if (SendGuest(GuestToken(g.Guest, home: true), DoorOf(g.Venue), HomeDoor(g.Home), g.CarFree)) GuestsSentHome++;
                break;
        }
    }

    /// <summary>
    /// The event is over: whoever is still on the way goes back from where they are, or does not set out after all. Those riding
    /// the metro or a bus are in nobody's way: they get there and are turned away at the door.
    /// </summary>
    private void TurnBackLatecomers()
    {
        if (Crowd.Running is not { } on) return;
        bool Coming(int token) => token < 0 && (~token & GuestGoingHome) == 0 && ~token >> GuestBits == on.Day % GuestDays;
        var (stayed, cars) = _carpool.CallOff(Coming);
        foreach (var car in Traffic.SendBack([.. cars.Select(c => new TripOwner(TripPurpose.Party, c.Party))]))
            _carpool.Arrived(car.Id); // never got on the road: nobody will hear of it again
        foreach (var token in stayed.Concat(cars.SelectMany(c => c.Riders))) Crowd.Dropped(~token & ((1 << GuestBits) - 1));
    }

    private int GuestToken(int guest, bool home) => ~(guest | Clock.Day % GuestDays << GuestBits | (home ? GuestGoingHome : 0));

    /// <summary>
    /// A trip by car or by a ride is over. A resident's goes to <see cref="Life"/>; a guest who has got to the venue is at the gate.
    /// Nobody asks after a guest on the way home, nor after one of an event of another day.
    /// </summary>
    private void PersonTripEnded(int token, bool failed, float seconds)
    {
        if (token >= 0)
        {
            Life.TripEnded(token, failed, seconds);
            return;
        }
        if (IsOutsider(token))
        {
            OutsiderTripEnded(token, failed);
            return;
        }
        var guest = ~token;
        if ((guest & GuestGoingHome) != 0 || Crowd.Running is not { } on || guest >> GuestBits != on.Day % GuestDays) return;
        Crowd.Arrived(guest & ((1 << GuestBits) - 1), failed);
    }

    /// <summary>Stands for "outside the map" where a road cell is asked for.</summary>
    private const int Beyond = int.MinValue;

    /// <summary>The road cell at a guest's home, -1 when it has none; <see cref="Beyond"/> for somebody from outside the map.</summary>
    private int HomeDoor(int home) => home < 0 ? Beyond : CellOf(home);

    /// <summary>
    /// Sends a guest from one road cell to another, either of which may be <see cref="Beyond"/>, the way <see cref="StartTrip"/> sends
    /// a resident shopping: by car, or by whatever ride is quicker.
    /// </summary>
    /// <returns>Whether they got under way.</returns>
    private bool SendGuest(int token, int fromDoor, int toDoor, bool carFree)
    {
        bool comingIn = fromDoor == Beyond, goingOut = toDoor == Beyond;
        // by road, an end outside is a gate; by transit it is any portal
        var from = comingIn ? GateFor(toDoor, token, inbound: true) : fromDoor;
        var to = goingOut ? GateFor(fromDoor, token, inbound: false) : toDoor;
        if (!comingIn && from < 0 || !goingOut && to < 0)
        {
            PersonTripEnded(token, true, 0);
            return false;
        }
        int start = comingIn ? OffMap : from, end = goingOut ? OffMap : to;
        var road = from >= 0 && to >= 0;
        var drive = road ? Traffic.Paths.TravelSeconds(from, to) + (comingIn ? GateWait(from) : 0) : float.PositiveInfinity;
        var trip = ChooseTrip(start, end, from, to, carFree, drive, TripChooser.ShopParkingSeconds);
        if (trip.Mode != ShopMode.Car) Transit.Board(token, start, end, trip.Ride, Clock.PhysicsSeconds);
        else if (road) _carpool.Join(from, to, new(token, Lost: 0), KindVisitor, comingIn);
        else PersonTripEnded(token, true, 0);
        return trip.Mode != ShopMode.Car || road;
    }

    /// <summary>A building has gone: nothing is held there any more, and whoever came for it goes home.</summary>
    private void ForgetVenue(int id)
    {
        Bookings.CancelAt(id);
        Crowd.VenueGone(id);
    }

    private void RestoreEvents(SaveGame.Data d)
    {
        Bookings.Restore(d.Events);
        if (d.Crowd is not { } crowd || Bookings.On(Clock.Day) is not { } today) return;
        OpenVenues(today);
        Crowd.Restore(crowd, today, GuestHomes(today));
    }
}
