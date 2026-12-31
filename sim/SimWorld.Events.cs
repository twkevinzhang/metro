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
    /// Each of today's venues as it was at midnight. One pulled down leaves latecomers standing in the street where its doors were,
    /// and its number may by then be another building's: the seed tells.
    /// </summary>
    private readonly Dictionary<int, (Doorway[] Doors, int Seed)> _venues = [];

    /// <summary>One end of a guest's trip: the doors, null for somewhere beyond the map, and the building they belong to, or -1.</summary>
    private readonly record struct GuestEnd(Doorway[]? Doors, int Lot);

    private GuestEnd VenueEnd(int venue)
    {
        if (!_venues.TryGetValue(venue, out var was)) return new([], -1);
        return Buildings.ElementAtOrDefault(venue) is { Doors.Length: > 0 } b && b.Seed == was.Seed ? new(b.Doors, venue) : new(Array.ConvertAll(was.Doors, d => d with { Side = -1 }), -1);
    }

    private GuestEnd HomeEnd(int home) => home < 0 ? new(null, -1) : new(DoorsOf(home), home);

    private void OpenVenues(in Booking b)
    {
        _venues.Clear();
        if (b.Kind == EventKind.Election)
            foreach (var school in EventVenues(b.Kind)) _venues[school.Id] = (school.Doors, school.Seed);
        else if (b.Venue >= 0 && b.Venue < Buildings.Count && Buildings[b.Venue] is { } venue) _venues[b.Venue] = (venue.Doors, venue.Seed);
    }

    private Crowd NewCrowd() => new(Clock, Residents.CarFreePercent, OnEvent);

    /// <summary>The buildings an event of this kind can be held at: of the right kind, and on a road.</summary>
    public IEnumerable<Building> EventVenues(EventKind kind)
    {
        var wanted = EventSpecs.Venue(kind);
        foreach (var b in Buildings)
            if (b is { AccessCell: >= 0 } && b.Kind == wanted && GuestsGetTo(b)) yield return b;
    }

    /// <summary>Whether this event can be booked now; if not, the first thing that stands in the way.</summary>
    public BookRefusal CanBook(in Booking b) => (int)b.Kind >= EventSpecs.Kinds ? BookRefusal.NoVenue : Bookings.Check(b, Clock.Day, Budget.Money, VenueFits(b));

    private bool VenueFits(in Booking b) => b.Kind == EventKind.Election ? EventVenues(b.Kind).Any()
        : b.Venue >= 0 && b.Venue < Buildings.Count && Buildings[b.Venue] is { AccessCell: >= 0 } venue && venue.Kind == EventSpecs.Venue(b.Kind) && GuestsGetTo(venue);

    /// <summary>Most guests of a show come by car: it cannot be held where none gets to. To a school people walk.</summary>
    private static bool GuestsGetTo(Building venue) => !Specs.IsPark(venue.Kind) || !Doors.OnlyOnFoot(venue.Doors);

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
        _venues.Clear();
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
                if (!walks && !_components.Meet(h.Doors, s.Doors)) continue;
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
            case GuestSetsOut g: SendGuest(GuestToken(g.Guest, home: false), HomeEnd(g.Home), VenueEnd(g.Venue), g.CarFree); break;
            case GuestGoesHome g:
                if (SendGuest(GuestToken(g.Guest, home: true), VenueEnd(g.Venue), HomeEnd(g.Home), g.CarFree)) GuestsSentHome++;
                break;
        }
    }

    /// <summary>
    /// The event is over: whoever is still on the way goes back from where they are, or does not set out after all. Those riding
    /// the metro or a bus are in nobody's way: they get there and are turned away at the door.
    /// </summary>
    private void TurnBackLatecomers()
    {
        if (Crowd.Running is { } on) TurnBack(Crowd, token => token < 0 && (~token & GuestGoingHome) == 0 && ~token >> GuestBits == on.Day % GuestDays);
    }

    private void TurnBack(Crowd crowd, Predicate<int> Coming)
    {
        var (stayed, cars) = _carpool.CallOff(Coming);
        foreach (var car in Traffic.SendBack([.. cars.Select(c => new TripOwner(TripPurpose.Party, c.Party))]))
            _carpool.Arrived(car.Id); // never got on the road: nobody will hear of it again
        foreach (var token in stayed.Concat(cars.SelectMany(c => c.Riders))) crowd.Dropped(~token & ((1 << GuestBits) - 1));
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
        if (IsFairGuest(token))
        {
            FairTripEnded(guest & ~FairBit, failed);
            return;
        }
        if ((guest & GuestGoingHome) != 0 || Crowd.Running is not { } on || guest >> GuestBits != on.Day % GuestDays) return;
        Crowd.Arrived(guest & ((1 << GuestBits) - 1), failed);
    }

    /// <summary>
    /// Sends a guest from one place to another, either of which may be beyond the map, the way <see cref="StartTrip"/> sends
    /// a resident shopping: by car, or by whatever ride is quicker.
    /// </summary>
    /// <returns>Whether they got under way.</returns>
    private bool SendGuest(int token, GuestEnd leaves, GuestEnd goes, bool carFree)
    {
        bool comingIn = leaves.Doors is null, goingOut = goes.Doors is null;
        // by road, an end outside is a gate; by transit it is any portal
        Doorway[] from = Doors.ForCars(leaves.Doors ?? []), to = Doors.ForCars(goes.Doors ?? []);
        if (comingIn) from = Doors.Street(GateFor(to, token, inbound: true));
        if (goingOut) to = Doors.Street(GateFor(from, token, inbound: false));
        if (leaves.Doors is { Length: 0 } || goes.Doors is { Length: 0 })
        {
            PersonTripEnded(token, true, 0);
            return false;
        }
        Doorsteps start = comingIn ? OffMap : leaves.Doors!, end = goingOut ? OffMap : goes.Doors!;
        var road = from.Length > 0 && to.Length > 0;
        var way = Traffic.Paths.Quickest(from, to);
        var drive = road ? way.Seconds + (comingIn ? GateWait(way.From.Cell) : 0) : float.PositiveInfinity;
        var trip = ChooseTrip(start, end, way.From.Cell, way.To.Cell, carFree, drive, TripChooser.ShopParkingSeconds);
        if (trip.Mode != ShopMode.Car) Transit.Board(token, start, end, trip.Ride, Clock.PhysicsSeconds);
        else if (road) _carpool.Join(way.From.Cell, way.To.Cell, new(token, Lost: 0), KindVisitor, comingIn, fromLot: leaves.Lot, toLot: goes.Lot);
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
