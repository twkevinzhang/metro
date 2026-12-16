namespace OpenCity.Sim;

/// <summary>
/// People who set off about the same time from about the same place to about the same place share a car. Every car on the road
/// is a real one, so there have to be fewer of them; and whoever is in one that is stuck is late.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>Owner of a shared car: this minus the id of the party in it.</summary>
    internal const int PartyOwnerBase = -1_500_000_000;
    private const int PartyIdWrap = 500_000_000;
    public const int CarSeats = 10;
    /// <summary>Cells between two homes, or two places of work, that still share a car.</summary>
    public const int ShareCells = 10;
    /// <summary>Minutes a car waits for more people. They know when it leaves, so nobody loses that time.</summary>
    public const int ShareMinutes = 20;

    private sealed class Party
    {
        public int Id, From, To;
        public byte Kind;
        /// <summary>Comes from outside, through a gate.</summary>
        public bool ComesIn;
        public long Leaves;
        /// <summary>Who is in it, and the seconds each had already lost before getting in.</summary>
        public readonly List<(int token, float lost)> People = [];
    }

    private readonly List<Party> _gathering = [];
    private readonly Dictionary<int, Party> _parties = [];
    private int _nextParty;

    /// <summary>People who have left the house but whose car has not set off yet.</summary>
    public int WaitingForCompany => _gathering.Sum(p => p.People.Count);
    /// <summary>People sitting in shared cars on the road, at a gate or in a lot.</summary>
    public int PeopleInCars => _parties.Values.Sum(p => p.People.Count);
    public int CarsWithPeople => _parties.Count;

    private void Share(int from, int to, int token, byte kind, bool comesIn, float lost = 0)
    {
        Int2 a = Grid.FromIndex(from), b = Grid.FromIndex(to);
        var component = ComponentOf(from);
        var party = _gathering.Find(p => p.Kind == kind && p.ComesIn == comesIn && (comesIn || Near(p.From, a)) && Near(p.To, b) && ComponentOf(p.From) == component);
        if (party is null)
        {
            party = new Party { Id = _nextParty, From = from, To = to, Kind = kind, ComesIn = comesIn, Leaves = Clock.Tick + ShareMinutes * SimClock.TicksPerGameMinute };
            _nextParty = (_nextParty + 1) % PartyIdWrap;
            _gathering.Add(party);
        }
        party.People.Add((token, lost));
        if (party.People.Count < CarSeats) return;
        _gathering.Remove(party);
        SetOff(party);

        static bool Near(int cell, Int2 c) => Grid.FromIndex(cell).ManhattanTo(c) <= ShareCells;
    }

    private void CarsLeave()
    {
        while (_gathering.Count > 0 && _gathering[0].Leaves <= Clock.Tick)
        {
            var party = _gathering[0];
            _gathering.RemoveAt(0);
            SetOff(party);
        }
    }

    private void SetOff(Party party)
    {
        _parties[party.Id] = party;
        var owner = PartyOwnerBase - party.Id;
        // the gate may have gone while they were waiting for each other
        if (party.ComesIn && !IsGate(party.From)) party.From = GateFor(party.To, party.Id, inbound: true);
        if (party.From < 0) OnPartyArrive(party.Id, true, 0);
        else if (party.ComesIn) EnterCity(party.From, party.To, owner, party.Kind);
        else Traffic.Spawn(party.From, party.To, owner, party.Kind, Clock.PhysicsSeconds);
    }

    private void OnPartyArrive(int id, bool failed, float travel)
    {
        if (!_parties.Remove(id, out var party)) return;
        foreach (var (token, lost) in party.People) OnArrive(token, failed, travel + lost);
    }
}
