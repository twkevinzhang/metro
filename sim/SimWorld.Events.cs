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
        if (b.Venue < 0)
            foreach (var school in PollingSchools()) _venues[school.Id] = (school.Doors, school.Seed);
        else if (b.Venue >= 0 && b.Venue < Buildings.Count && Buildings[b.Venue] is { } venue) _venues[b.Venue] = (venue.Doors, venue.Seed);
    }

    private Crowd NewCrowd() => new(Clock, Residents.CarFreePercent, OnEvent);

    /// <summary>Where events are held: the landmark of the city, once cars get to it; null as long as there is none.</summary>
    public Building? EventVenue => Signature is { AccessCell: >= 0 } hall && !Doors.OnlyOnFoot(hall.Doors) ? hall : null;

    /// <summary>Where people vote in an election booked before there were landmarks to hold it at.</summary>
    private IEnumerable<Building> PollingSchools() => Buildings.Where(b => b is { Kind: BuildingKind.ElementarySchool, AccessCell: >= 0 }).Select(b => b!);

    /// <summary>Whether this event can be booked now; if not, the first thing that stands in the way.</summary>
    public BookRefusal CanBook(in Booking b) => (int)b.Kind >= EventSpecs.Kinds ? BookRefusal.NoVenue
        : Bookings.Check(b, Clock.Day, Budget.Money, EventVenue is { } hall && hall.Id == b.Venue, EventVenue?.Kind == BuildingKind.ConventionCenter);

    /// <summary>Whether this event can be booked at the city's landmark.</summary>
    public BookRefusal CanBook(EventKind kind, EventSize size, int day) => CanBook(AtVenue(kind, size, day));

    /// <summary>An election has no size.</summary>
    private Booking AtVenue(EventKind kind, EventSize size, int day) => new(kind, kind == EventKind.Election ? EventSize.Small : size, EventVenue?.Id ?? -1, day);

    /// <summary>Books an event at the city's landmark and pays for it.</summary>
    public bool BookEvent(EventKind kind, EventSize size, int day)
    {
        var b = AtVenue(kind, size, day);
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
        _flew.Clear();
        _venues.Clear();
        if (Bookings.On(Clock.Day) is not { } today) return;
        OpenVenues(today);
        Crowd.Open(today, GuestHomes(today));
    }

    /// <summary>
    /// Between the doors opening and the end, once a minute: a landmark without power or water closes, and whoever is inside goes home.
    /// </summary>
    private void EventMinute(int minute)
    {
        if (Crowd.Running is { } on && minute >= EventSpecs.Doors(on.Kind).From && minute < EventSpecs.EndsAt(on.Kind)
            && Signature is { HasUtilities: false } dark && dark.Id == on.Venue) Crowd.VenueGone(dark.Id);
    }

    /// <summary>Every lived-in home, and where its people would go: to the venue, or in an election without one to the nearest school they can get to.</summary>
    private List<HomeGuests> GuestHomes(in Booking b)
    {
        var homes = new List<HomeGuests>();
        List<Building>? schools = b.Venue < 0 ? [.. PollingSchools()] : null;
        var hall = b.Kind == EventKind.Election && b.Venue >= 0 && b.Venue < Buildings.Count ? Buildings[b.Venue] : null;
        foreach (var h in Buildings)
        {
            if (h is not { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false, Occupants: > 0 }) continue;
            if (hall is not null)
            {
                // whoever lives close by walks, the others drive if their street leads there
                var near = Reach.Covers(hall.Cell, hall.Size, h.Cell, EventSpecs.ElectionWalkRadius);
                homes.Add(new(h.Id, h.Occupants, near || _components.Meet(h.Doors, hall.Doors) ? hall.Id : -1, near));
                continue;
            }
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
        if (leaves.Doors is { Length: 0 } || goes.Doors is { Length: 0 })
        {
            PersonTripEnded(token, true, 0);
            return false;
        }
        // whoever flew in flies home
        if (goes.Doors is null && _flew.Remove(GuestOf(token)) && LandmarkOf(PortStage) is { Doors.Length: > 0 } airport) goes = new(airport.Doors, airport.Id);
        var (start, end, road, way, trip) = WayOf(token, leaves, goes, carFree);
        if (leaves.Doors is null && HasSeat && OpenAirport is { } port && WayOf(token, new(port.Doors, port.Id), goes, carFree) is var flight && flight.Trip.Beats(trip))
        {
            (leaves, (start, end, road, way, trip)) = (new(port.Doors, port.Id), flight);
            Flights.Lands();
            Flights.WentBy(trip.Mode);
            _flew.Add(GuestOf(token));
        }
        if (trip.Mode != ShopMode.Car) Transit.Board(token, start, end, trip.Ride, Clock.PhysicsSeconds);
        else if (road) _carpool.Join(way.From.Cell, way.To.Cell, new(token, Lost: 0), KindVisitor, comesIn: leaves.Doors is null, fromLot: leaves.Lot, toLot: goes.Lot);
        else PersonTripEnded(token, true, 0);
        return trip.Mode != ShopMode.Car || road;
    }

    /// <summary>The way a guest would choose from one place to another just now.</summary>
    /// <returns>Where a ride would start and end, whether there is a road, the drive, and what they choose.</returns>
    private (Doorsteps Start, Doorsteps End, bool Road, (Doorway From, Doorway To, float Seconds) Way, TripChoice Trip) WayOf(int token, GuestEnd leaves, GuestEnd goes, bool carFree)
    {
        // by road, an end outside is a gate; by transit it is any portal
        Doorway[] from = Doors.ForCars(leaves.Doors ?? []), to = Doors.ForCars(goes.Doors ?? []);
        if (leaves.Doors is null) from = Doors.Street(GateFor(to, token, inbound: true));
        if (goes.Doors is null) to = Doors.Street(GateFor(from, token, inbound: false));
        Doorsteps start = leaves.Doors is null ? OffMap : leaves.Doors, end = goes.Doors is null ? OffMap : goes.Doors;
        var road = from.Length > 0 && to.Length > 0;
        var way = Traffic.Paths.Quickest(from, to);
        return (start, end, road, way, ChooseTrip(start, end, way.From.Cell, way.To.Cell, carFree, road ? way.Seconds : float.PositiveInfinity, TripChooser.ShopParkingSeconds));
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
