namespace OpenCity.Sim;

/// <summary>
/// Events: what may be booked, and getting the people of one there and back. Who comes when is up to <see cref="Crowd"/>;
/// its guests travel like everybody else, by car or by whatever ride is quicker.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>A guest's trip goes by a number below zero, which no resident's ever is: the guest, the day of the event and whether they are on the way home.</summary>
    private const int GuestBits = 21, GuestDays = 64, GuestGoingHome = 1 << 28;

    /// <summary>The events booked and held.</summary>
    public EventBook Bookings { get; } = new();
    /// <summary>The people of the event under way.</summary>
    public Crowd Crowd { get; }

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
    private void EventsDaily()
    {
        if (Crowd.Running is not null)
        {
            Bookings.Close(Crowd.Close());
            Emit(SimEvent.EventOver);
        }
        if (Bookings.On(Clock.Day) is { } today) Crowd.Open(today, GuestHomes(today));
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
            case GuestSetsOut g: SendGuest(GuestToken(g.Guest, home: false), g.Home < 0 ? Residents.Outside : g.Home, g.Venue, g.CarFree); break;
            case GuestGoesHome g: SendGuest(GuestToken(g.Guest, home: true), g.Venue, g.Home < 0 ? Residents.Outside : g.Home, g.CarFree); break;
        }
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
        var guest = ~token;
        if ((guest & GuestGoingHome) != 0 || Crowd.Running is not { } on || guest >> GuestBits != on.Day % GuestDays) return;
        Crowd.Arrived(guest & ((1 << GuestBits) - 1), failed);
    }

    /// <summary>Sends a guest from one building to another, either of which may be outside the map, the way <see cref="StartTrip"/> sends a resident shopping.</summary>
    private void SendGuest(int token, int place, int destination, bool carFree)
    {
        var (from, to) = TripBetween(place, destination, token);
        int start = place == Residents.Outside ? OffMap : from, end = destination == Residents.Outside ? OffMap : to;
        if (start == -1 || end == -1)
        {
            PersonTripEnded(token, true, 0);
            return;
        }
        var comingIn = place == Residents.Outside;
        var road = from >= 0 && to >= 0;
        var drive = road ? Traffic.Paths.TravelSeconds(from, to) + (comingIn ? GateWait(from) : 0) : float.PositiveInfinity;
        var trip = ChooseTrip(start, end, from, to, carFree, drive, TripChooser.ShopParkingSeconds);
        if (trip.Mode != ShopMode.Car) Transit.Board(token, start, end, trip.Ride, Clock.PhysicsSeconds);
        else if (road) _carpool.Join(from, to, new(token, Lost: 0), KindVisitor, comingIn);
        else PersonTripEnded(token, true, 0);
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
        if (d.Crowd is { } crowd && Bookings.On(Clock.Day) is { } today) Crowd.Restore(crowd, today, GuestHomes(today));
    }
}
