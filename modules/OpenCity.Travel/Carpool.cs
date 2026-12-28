namespace OpenCity.Sim;

/// <summary>What can be tried out in a running city about sharing cars.</summary>
public sealed class CarpoolSettings
{
    /// <summary>People who fit in one shared car.</summary>
    public int Seats { get; set; } = 4;
}

/// <summary>A shared car sets off. The answer, <see cref="Carpool.Arrived"/>, may come before this has been dealt with.</summary>
/// <param name="ComesIn">From outside, through the gate <paramref name="From"/>, which may have gone while they were waiting for each other.</param>
/// <param name="Kind">One of <see cref="VehicleKinds"/>.</param>
/// <param name="FromLot">The building it comes out of, -1 when it does not come out of any.</param>
/// <param name="ToLot">The building it goes into, or -1.</param>
public readonly record struct CarLeaves(int PartyId, int From, int To, bool ComesIn, byte Kind, int FromLot = -1, int ToLot = -1);

/// <summary>Somebody in a shared car, by the token of their trip, and the physics seconds they had already lost before getting in.</summary>
/// <param name="Goal">The building they walk to once the car is parked, -1 when it takes them all the way.</param>
public readonly record struct Rider(int Token, float Lost, int Goal = -1);

/// <summary>Who was in a car that got somewhere, the road cell it was going to, and the building it has a space at, or -1.</summary>
public readonly record struct PartyThere(IReadOnlyList<Rider> Riders, int To, int Place);

/// <summary>Somebody who goes by car: in which party, once it has set off, else -1; and the road cell they set out from.</summary>
public readonly record struct CarRider(int Token, int Party, int From);

/// <summary>
/// People who set off about the same time from about the same place to about the same place share a car. Every car on the road
/// is a real one, so there have to be fewer of them; and whoever is in one that is stuck is late.
/// </summary>
/// <param name="send">Told of every car that sets off.</param>
public sealed class Carpool(RoadComponents components, SimClock clock, CarpoolSettings settings, Action<CarLeaves> send)
{
    private const int PartyIdWrap = 500_000_000;
    /// <summary>Cells between two homes, or two places of work, that still share a car.</summary>
    public const int ShareCells = 10;
    /// <summary>Minutes a car waits for more people. They know when it leaves, so nobody loses that time.</summary>
    public const int ShareMinutes = 10;

    private sealed class Party
    {
        public int Id, From, To;
        /// <summary>The space it has been given and the building that is at, and the car park it stands in before it sets off; -1 without.</summary>
        public int Car, Place, Lot;
        /// <summary>The buildings it comes out of and goes into: those of whoever was first.</summary>
        public int FromLot, ToLot;
        public byte Kind;
        /// <summary>Comes from outside, through a gate.</summary>
        public bool ComesIn;
        public long Leaves;
        public readonly List<Rider> People = [];
    }

    private readonly List<Party> _gathering = [];
    private readonly Dictionary<int, Party> _parties = [];
    private int _nextParty;

    /// <summary>People who have left the house but whose car has not set off yet.</summary>
    public int WaitingForCompany => _gathering.Sum(p => p.People.Count);
    /// <summary>People sitting in shared cars on the road, at a gate or in a lot.</summary>
    public int PeopleInCars => _parties.Values.Sum(p => p.People.Count);
    public int CarsWithPeople => _parties.Count;

    /// <summary>The space of a car that still waits for company, would take somebody along from here and is going to park at that building; -1 when there is none.</summary>
    public int CarTo(int from, byte kind, bool comesIn, int place)
    {
        var a = Grid.FromIndex(from);
        var component = components.Of(from);
        return _gathering.Find(p => p.Car >= 0 && p.Place == place && SetsOutLike(p, kind, comesIn, a, component))?.Car ?? -1;
    }

    /// <summary>Somebody drives from one road cell to another: with those already waiting to go the same way, or else as the first of a new party. A car that is full sets off at once.</summary>
    /// <param name="car">The space they have been given, or share: nobody but those with the same one gets in. -1 where none is needed.</param>
    /// <param name="place">The building that space is at.</param>
    /// <param name="lot">The car park their car stands in, -1 when it is at the door.</param>
    /// <param name="fromLot">The building it is that they drive out of, when it is not a car park.</param>
    /// <param name="toLot">The building they drive into.</param>
    public void Join(int from, int to, Rider rider, byte kind, bool comesIn, int car = -1, int place = -1, int lot = -1, int fromLot = -1, int toLot = -1)
    {
        Int2 a = Grid.FromIndex(from), b = Grid.FromIndex(to);
        var component = components.Of(from);
        var party = car >= 0
            ? _gathering.Find(p => p.Car == car)
            : _gathering.Find(p => p.Car < 0 && p.Lot == lot && SetsOutLike(p, kind, comesIn, a, component) && Near(p.To, b));
        if (party is null)
        {
            party = new Party { Id = _nextParty, From = from, To = to, Car = car, Place = place, Lot = lot, FromLot = lot >= 0 ? lot : fromLot, ToLot = toLot, Kind = kind, ComesIn = comesIn, Leaves = clock.Tick + ShareMinutes * SimClock.TicksPerGameMinute };
            _nextParty = (_nextParty + 1) % PartyIdWrap;
            _gathering.Add(party);
        }
        party.People.Add(rider);
        if (party.People.Count < settings.Seats) return;
        _gathering.Remove(party);
        SetOff(party);
    }

    private bool SetsOutLike(Party p, byte kind, bool comesIn, Int2 from, int component) =>
        p.Kind == kind && p.ComesIn == comesIn && (comesIn || Near(p.From, from)) && components.Of(p.From) == component;

    private static bool Near(int cell, Int2 c) => Grid.FromIndex(cell).ManhattanTo(c) <= ShareCells;

    /// <summary>Finds everybody who is in a car or waits for company.</summary>
    public void Riders(List<CarRider> into)
    {
        into.Clear();
        foreach (var p in _gathering)
            foreach (var r in p.People) into.Add(new(r.Token, -1, p.From));
        foreach (var p in _parties.Values)
            foreach (var r in p.People) into.Add(new(r.Token, p.Id, p.From));
    }

    /// <summary>Those who have waited long enough set off, however few they are.</summary>
    public void Minute()
    {
        while (_gathering.Count > 0 && _gathering[0].Leaves <= clock.Tick)
        {
            var party = _gathering[0];
            _gathering.RemoveAt(0);
            SetOff(party);
        }
    }

    /// <summary>
    /// Some who are on their way are not to go after all. Those still waiting for company drop out. Of the cars that have set off,
    /// those with nobody but them are named, for whoever has the road to turn round; they stay on the books until they arrive.
    /// </summary>
    public (List<int> Stayed, List<(int Party, List<int> Riders)> Cars) CallOff(Predicate<int> called)
    {
        var stayed = new List<int>();
        foreach (var party in _gathering)
        {
            stayed.AddRange(party.People.Where(r => called(r.Token)).Select(r => r.Token));
            party.People.RemoveAll(r => called(r.Token));
        }
        _gathering.RemoveAll(p => p.People.Count == 0);
        var cars = _parties.Values.Where(p => p.People.TrueForAll(r => called(r.Token))).OrderBy(p => p.Id)
            .Select(p => (p.Id, p.People.Select(r => r.Token).ToList())).ToList();
        return (stayed, cars);
    }

    /// <summary>The car may be there before this returns, so it has to be on the books by now.</summary>
    private void SetOff(Party party)
    {
        _parties[party.Id] = party;
        send(new CarLeaves(party.Id, party.From, party.To, party.ComesIn, party.Kind, party.FromLot, party.ToLot));
    }

    /// <summary>The door a car that sets off has left by.</summary>
    public void TookDoor(int partyId, int from)
    {
        if (_parties.TryGetValue(partyId, out var party)) party.From = from;
    }

    /// <summary>A car is where it was going, or failed to get there: who was in it, in the order they got in. Nobody when it is not known (any more).</summary>
    public PartyThere Arrived(int partyId) => _parties.Remove(partyId, out var party) ? new(party.People, party.To, party.Place) : new([], -1, -1);
}
