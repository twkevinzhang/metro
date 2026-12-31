namespace OpenCity.Sim;

/// <summary>An event that is to be held.</summary>
/// <param name="Size">Of no matter for an election.</param>
/// <param name="Venue">The building it is held at; -1 for an election from an older save, which is held at every school.</param>
/// <param name="Day">Of the calendar, as <see cref="SimClock.Day"/> counts them.</param>
public readonly record struct Booking(EventKind Kind, EventSize Size, int Venue, int Day);

/// <summary>Why an event cannot be booked, the first thing to put right first.</summary>
public enum BookRefusal : byte { None, NoMoney, TooSoon, TooLate, DayTaken, CoolingDown, NoVenue, NotWeekend, FairDay }

/// <summary>What became of an event.</summary>
/// <param name="Planned">People who were to come.</param>
/// <param name="Missed">Those of them who never got in.</param>
/// <param name="Income">Paid at the gate.</param>
/// <param name="Trade">Tax that shops and malls paid beyond that of any other day; see <see cref="EventSpecs.ShopBoost(EventKind, EventSize)"/>.</param>
public readonly record struct EventReport(EventKind Kind, EventSize Size, int Day, int Planned, int Admitted, int Missed, long Income, long Fee, long Trade = 0)
{
    /// <summary>What the city is better off by.</summary>
    public long Net => Income + Trade - Fee;
}

/// <summary>What a save keeps of the events: those booked as kind, size, venue and day; the day each kind was last held; the reports, newest first.</summary>
public sealed record SavedEvents(int[][] Booked, int[] LastHeld, long[][] Recent);

/// <summary>The events the city has booked and held: what may be booked when, and what came of each.</summary>
public sealed class EventBook
{
    private const int Never = int.MinValue / 2;

    private readonly List<Booking> _booked = [];
    private readonly List<EventReport> _recent = [];
    private readonly int[] _lastHeld = [Never, Never, Never];

    /// <summary>Events to come, the next one first.</summary>
    public IReadOnlyList<Booking> Booked => _booked;
    /// <summary>The last events held, newest first.</summary>
    public IReadOnlyList<EventReport> Recent => _recent;

    /// <summary>Whether this event can be booked today, and if not, the first thing that stands in the way.</summary>
    /// <param name="venueFits">Whether the place it names stands, may hold events and has a road.</param>
    /// <param name="holdsFairs">Whether that place is taken on the days of the fair.</param>
    public BookRefusal Check(in Booking b, int today, long money, bool venueFits, bool holdsFairs = false)
    {
        if (!venueFits) return BookRefusal.NoVenue;
        if (b.Kind == EventKind.Sports && !EventSpecs.IsWeekend(b.Day)) return BookRefusal.NotWeekend;
        if (holdsFairs && EventSpecs.IsFairDay(b.Day)) return BookRefusal.FairDay;
        if (b.Day < today + EventSpecs.BookFromDays) return BookRefusal.TooSoon;
        if (b.Day > today + EventSpecs.BookToDays) return BookRefusal.TooLate;
        if (On(b.Day) is not null) return BookRefusal.DayTaken;
        if (b.Day - _lastHeld[(int)b.Kind] < EventSpecs.CooldownDays) return BookRefusal.CoolingDown;
        foreach (var other in _booked)
            if (other.Kind == b.Kind && Math.Abs(other.Day - b.Day) < EventSpecs.CooldownDays) return BookRefusal.CoolingDown;
        return money < EventSpecs.Fee(b.Kind, b.Size) ? BookRefusal.NoMoney : BookRefusal.None;
    }

    /// <summary>Books an event that <see cref="Check"/> let through. Returns what it costs, which is due now and never paid back.</summary>
    public long Book(in Booking b)
    {
        var day = b.Day;
        var at = _booked.FindIndex(o => o.Day > day);
        _booked.Insert(at < 0 ? _booked.Count : at, b);
        return EventSpecs.Fee(b.Kind, b.Size);
    }

    /// <summary>The event booked for a day, if any.</summary>
    public Booking? On(int day)
    {
        foreach (var b in _booked)
            if (b.Day == day) return b;
        return null;
    }

    /// <summary>A building has gone: whatever was to be held there is off.</summary>
    public void CancelAt(int venue)
    {
        if (venue >= 0) _booked.RemoveAll(b => b.Venue == venue);
    }

    /// <summary>An event is over: it leaves the bookings, its kind rests for a while, and its figures are kept.</summary>
    public void Close(in EventReport report)
    {
        var day = report.Day;
        _booked.RemoveAll(b => b.Day == day);
        _lastHeld[(int)report.Kind] = day;
        _recent.Insert(0, report);
        if (_recent.Count > EventSpecs.RecentEvents) _recent.RemoveAt(_recent.Count - 1);
    }

    /// <summary>Days from today until an event of this kind may be held again; 0 when it may.</summary>
    public int CooldownLeft(EventKind k, int today) => Math.Max(0, _lastHeld[(int)k] + EventSpecs.CooldownDays - today);

    public SavedEvents Capture() => new(
        [.. _booked.Select(b => new[] { (int)b.Kind, (int)b.Size, b.Venue, b.Day })],
        [.. _lastHeld],
        [.. _recent.Select(r => new[] { (long)r.Kind, (long)r.Size, r.Day, r.Planned, r.Admitted, r.Missed, r.Income, r.Fee, r.Trade })]);

    /// <summary>Takes up where a save left off; null for a save from before there were events.</summary>
    public void Restore(SavedEvents? d)
    {
        _booked.Clear();
        _recent.Clear();
        Array.Fill(_lastHeld, Never);
        if (d is null) return;
        foreach (var b in d.Booked)
            if (b is [var kind, var size, var venue, var day] && kind is >= 0 and < EventSpecs.Kinds) Book(new((EventKind)kind, (EventSize)size, venue, day));
        for (var k = 0; k < Math.Min(d.LastHeld.Length, _lastHeld.Length); k++) _lastHeld[k] = d.LastHeld[k];
        foreach (var r in d.Recent.Take(EventSpecs.RecentEvents))
            if (r is [var kind, var size, var day, var planned, var admitted, var missed, var income, var fee, .. var later])
                _recent.Add(new((EventKind)kind, (EventSize)size, (int)day, (int)planned, (int)admitted, (int)missed, income, fee, later is [var trade, ..] ? trade : 0));
    }
}
