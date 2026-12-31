namespace OpenCity.Sim;

/// <summary>The people of one home who could come to an event.</summary>
/// <param name="Home">Its building number.</param>
/// <param name="People">Who lives there.</param>
/// <param name="Venue">Where they would go; -1 when there is nowhere they can get to.</param>
/// <param name="Walks">They live next to it: no trip, they are simply there.</param>
public readonly record struct HomeGuests(int Home, int People, int Venue, bool Walks);

/// <summary>What a save keeps of an event under way: the takings so far, and how many of each home got in, as home and number. Whoever is on the way or inside is not kept.</summary>
public sealed record SavedCrowd(int Admitted, int Missed, long Income, int[][] WentOut);

/// <summary>
/// The people of one event: who comes from where and when, who gets in and pays, and when they all go home again.
/// They have no names, only a number for the day; getting them there and back is somebody else's business.
/// </summary>
/// <param name="carFreePercent">How many in a hundred people have no car.</param>
/// <param name="report">Told of everything the crowd wants done.</param>
public sealed class Crowd(SimClock clock, int carFreePercent, Action<EventEvent> report)
{
    private const int MinutesPerDay = 1440;
    /// <summary>People set out from this long before the doors open until this long before they close: on empty roads that is just in time.</summary>
    private const int EarlyMinutes = 60, LastMinutes = 30;

    private enum Where : byte { AtHome, OnTheWay, Inside, Gone }

    private Booking? _running;
    private int[] _home = [], _venue = [];
    private Where[] _where = [];
    private int _guests;
    /// <summary>By minute of the day: who sets out, who leaves, and who walks in from next door (home and venue).</summary>
    private readonly List<int>[] _setOut = Buckets<int>(), _leave = Buckets<int>();
    private readonly List<(int Home, int Venue)>[] _walkIn = Buckets<(int, int)>();
    /// <summary>Who is inside, in the order they came.</summary>
    private readonly List<int> _inside = [];
    private readonly Dictionary<int, int> _wentOut = [];
    private readonly HashSet<int> _gone = [];
    private readonly Dictionary<int, int> _paying = [];

    private static List<T>[] Buckets<T>()
    {
        var b = new List<T>[MinutesPerDay];
        for (var i = 0; i < b.Length; i++) b[i] = [];
        return b;
    }

    /// <summary>The event under way, if any.</summary>
    public Booking? Running => _running;
    /// <summary>People who were to come, those who got in, and those known not to have.</summary>
    public int Planned { get; private set; }
    /// <summary>Those among <see cref="Planned"/> who come from outside the map.</summary>
    public int FromOutside { get; private set; }
    public int Admitted { get; private set; }
    public int Missed { get; private set; }
    /// <summary>What those who got in have paid.</summary>
    public long Income { get; private set; }

    /// <summary>
    /// At midnight of the day: who comes, from where and when. Of a concert or a match a fixed share comes from outside the map; the rest are
    /// taken from the homes by how many live there, as far as there are people. Of an election, a share of every home goes to its own venue.
    /// </summary>
    /// <param name="fromMinute">Whoever would have set out before is taken to have done so already.</param>
    /// <param name="asked">How many are asked to come, when that goes by more than the kind and the size.</param>
    public void Open(in Booking b, IReadOnlyList<HomeGuests> homes, int fromMinute = 0, int? asked = null)
    {
        Clear();
        FromOutside = 0;
        _running = b;
        var (doorsFrom, doorsTo) = EventSpecs.Doors(b.Kind);
        if (b.Kind == EventKind.Election)
        {
            foreach (var h in homes)
            {
                if (h.Venue < 0 || h.People <= 0) continue;
                var voters = (int)Math.Floor(h.People * (double)EventSpecs.ElectionTurnout + 1e-6);
                Planned += voters;
                for (var i = 0; i < voters; i++)
                {
                    if (!h.Walks) Add(h.Home, h.Venue);
                    else if (Minute(doorsFrom, doorsTo, Turns.Of(Planned - voters + i + b.Day * 7919L)) is var minute && minute >= fromMinute) _walkIn[minute].Add((h.Home, h.Venue));
                }
            }
            Schedule(b.Day, doorsFrom, doorsTo - LastMinutes, fromMinute);
            return;
        }

        var audience = asked ?? EventSpecs.Audience(b.Kind, b.Size);
        var outsiders = (int)Math.Round(audience * (double)EventSpecs.OutsiderShare(b.Kind));
        foreach (var (home, people) in Share(homes, audience - outsiders))
            for (var i = 0; i < people; i++) Add(home, b.Venue);
        for (var i = 0; i < outsiders; i++) Add(-1, b.Venue);
        FromOutside = outsiders;
        Planned = _guests;
        Schedule(b.Day, doorsFrom - EarlyMinutes, doorsTo - LastMinutes, fromMinute);
    }

    /// <summary>So many people shared out among the homes that can get there, by who lives in each, to the last one; no home sends more than it holds.</summary>
    private static List<(int Home, int People)> Share(IReadOnlyList<HomeGuests> homes, int people)
    {
        var from = new List<(int Home, int People)>();
        long all = 0;
        foreach (var h in homes)
            if (h.Venue >= 0 && h.People > 0) all += h.People;
        if (all == 0) return from;
        people = (int)Math.Min(people, all);
        var odd = new List<(double Left, int At)>();
        var given = 0;
        foreach (var h in homes)
        {
            if (h.Venue < 0 || h.People <= 0) continue;
            var due = (double)people * h.People / all;
            var whole = (int)Math.Floor(due);
            odd.Add((due - whole, from.Count));
            from.Add((h.Home, whole));
            given += whole;
        }
        // the ones left over go where the largest part of a person was cut off; among equals, to the first
        odd.Sort((a, b) => a.Left != b.Left ? b.Left.CompareTo(a.Left) : a.At.CompareTo(b.At));
        for (var i = 0; given < people; i++, given++) from[odd[i].At] = (from[odd[i].At].Home, from[odd[i].At].People + 1);
        return from;
    }

    private void Add(int home, int venue)
    {
        if (_guests == _home.Length)
        {
            var room = Math.Max(256, _guests * 2);
            Array.Resize(ref _home, room);
            Array.Resize(ref _venue, room);
            Array.Resize(ref _where, room);
        }
        (_home[_guests], _venue[_guests], _where[_guests]) = (home, venue, Where.AtHome);
        _guests++;
    }

    /// <summary>Gives every guest the minute they set out, spread evenly between two minutes without dice.</summary>
    private void Schedule(int day, int from, int to, int fromMinute)
    {
        for (var g = 0; g < _guests; g++)
        {
            var minute = Minute(from, to, Turns.Of(g + day * 7919L));
            if (minute >= fromMinute) _setOut[minute].Add(g);
            else _where[g] = Where.Gone;
        }
    }

    private static int Minute(int from, int to, double share) => Math.Clamp(from + (int)(share * (to - from)), 0, MinutesPerDay - 1);

    private bool CarFree(int guest) => Turns.Other(guest) * 100 < carFreePercent;

    /// <summary>Whoever is due this minute sets out, walks in or goes home; when the event is over, everybody inside is given their minute to leave.</summary>
    public void Minute(int minute)
    {
        if (_running is not { } b || minute is < 0 or >= MinutesPerDay) return;
        foreach (var g in _setOut[minute])
        {
            if (_where[g] != Where.AtHome || _gone.Contains(_venue[g])) continue;
            _where[g] = Where.OnTheWay;
            report(new GuestSetsOut(g, _home[g], _venue[g], CarFree(g)));
        }
        _setOut[minute].Clear();

        if (_walkIn[minute].Count > 0)
        {
            _paying.Clear();
            foreach (var (home, venue) in _walkIn[minute])
            {
                if (_gone.Contains(venue)) continue;
                Pay(b.Kind, home);
                _paying[venue] = _paying.GetValueOrDefault(venue) + EventSpecs.PerHead(b.Kind);
            }
            _walkIn[minute].Clear();
            foreach (var (venue, amount) in _paying) report(new Paid(venue, amount));
        }

        var over = minute == EventSpecs.EndsAt(b.Kind);
        if (over) report(new LatecomersTurnBack());
        if (over && b.Kind != EventKind.Election)
        {
            for (var i = 0; i < _inside.Count; i++)
                _leave[Math.Min(MinutesPerDay - 1, minute + (int)((long)i * EventSpecs.LeaveMinutes / _inside.Count))].Add(_inside[i]);
            _inside.Clear();
        }
        foreach (var g in _leave[minute])
            if (_where[g] == Where.Inside) GoHome(g);
        _leave[minute].Clear();
    }

    /// <summary>A guest's trip to the venue is over. In time and in one piece they get in and pay; too late, or with the venue gone, they turn round at once.</summary>
    public void Arrived(int guest, bool failed)
    {
        if (_running is not { } b || guest < 0 || guest >= _guests || _where[guest] != Where.OnTheWay) return;
        if (failed)
        {
            // they never got there: wherever they are stuck, they are not at the gate to be sent home from
            _where[guest] = Where.Gone;
            Missed++;
            return;
        }
        if (_gone.Contains(_venue[guest]) || clock.MinuteOfDay >= EventSpecs.Doors(b.Kind).To)
        {
            Missed++;
            GoHome(guest);
            return;
        }
        _where[guest] = Where.Inside;
        Pay(b.Kind, _home[guest]);
        report(new Paid(_venue[guest], EventSpecs.PerHead(b.Kind)));
        if (b.Kind == EventKind.Election) _leave[Math.Min(MinutesPerDay - 1, clock.MinuteOfDay + EventSpecs.ElectionStayMinutes)].Add(guest);
        else _inside.Add(guest);
    }

    /// <summary>A guest has been stopped on the way and sent back: they never got in.</summary>
    public void Dropped(int guest)
    {
        if (guest < 0 || guest >= _guests || _where[guest] != Where.OnTheWay) return;
        _where[guest] = Where.Gone;
        Missed++;
    }

    private void Pay(EventKind kind, int home)
    {
        Admitted++;
        Income += EventSpecs.PerHead(kind);
        if (home >= 0) _wentOut[home] = _wentOut.GetValueOrDefault(home) + 1;
    }

    private void GoHome(int guest)
    {
        _where[guest] = Where.Gone;
        report(new GuestGoesHome(guest, _venue[guest], _home[guest], CarFree(guest)));
    }

    /// <summary>A building has gone. If people were to come to it, nobody else is let in or sets out for it, and those inside go home now.</summary>
    public void VenueGone(int venue)
    {
        if (_running is null || !_gone.Add(venue)) return;
        for (var g = 0; g < _guests; g++)
            if (_venue[g] == venue && _where[g] == Where.Inside) GoHome(g);
        _inside.RemoveAll(g => _venue[g] == venue);
    }

    /// <summary>People of this home who got in today.</summary>
    public int WentOutFrom(int home) => _wentOut.GetValueOrDefault(home);

    /// <summary>The day is over: what came of the event. Whoever never got in was missed.</summary>
    public EventReport Close()
    {
        if (_running is not { } b) return default;
        var report = new EventReport(b.Kind, b.Size, b.Day, Planned, Admitted, Planned - Admitted, Income, EventSpecs.Fee(b.Kind, b.Size));
        Clear();
        return report;
    }

    private void Clear()
    {
        _running = null;
        _guests = Planned = Admitted = Missed = 0;
        Income = 0;
        foreach (var list in _setOut) list.Clear();
        foreach (var list in _leave) list.Clear();
        foreach (var list in _walkIn) list.Clear();
        _inside.Clear();
        _wentOut.Clear();
        _gone.Clear();
    }

    /// <summary>What a save keeps of the event under way; null when there is none.</summary>
    public SavedCrowd? Capture() => _running is null ? null
        : new(Admitted, Missed, Income, [.. _wentOut.OrderBy(h => h.Key).Select(h => new[] { h.Key, h.Value })]);

    /// <summary>Takes up an event where a save left off: the same people as at midnight, of whom those due before now have had their turn.</summary>
    public void Restore(SavedCrowd d, in Booking b, IReadOnlyList<HomeGuests> homes, int? asked = null)
    {
        Open(b, homes, fromMinute: clock.MinuteOfDay, asked);
        (Admitted, Missed, Income) = (d.Admitted, d.Missed, d.Income);
        foreach (var h in d.WentOut)
            if (h is [var home, var people]) _wentOut[home] = people;
    }
}
