namespace OpenCity.Sim;

/// <summary>What the shoppers from outside the map want done.</summary>
public abstract record OutsideShopperEvent;

/// <summary>Somebody sets out for a mall from outside, or from there for home.</summary>
/// <param name="Flown">By way of the airport.</param>
public sealed record OutsiderSetsOut(int Shopper, int Mall, bool Home, bool Flown = false) : OutsideShopperEvent;

/// <summary>How somebody's way to a mall ended.</summary>
/// <param name="Found">What they found there, <see cref="MallVisit.Gone"/> when they never got there.</param>
public sealed record OutsiderCame(int Shopper, int Mall, ShopMode By, MallVisit Found, bool Flown = false) : OutsideShopperEvent;

/// <summary>
/// People from outside the map who come to a mall and leave again: how many for each, when, and what they find. They come on top of the
/// customers who live here and take nobody's place. They have no names, only a number for the trip; getting them there and back is somebody else's business.
/// </summary>
/// <param name="states">What is kept about each mall, by building number.</param>
/// <param name="minuteOf">The minute of the day by which a share of those who come has set out, between two minutes.</param>
/// <param name="report">Told of everything they want done.</param>
public sealed class OutsideShoppers(IBuildings buildings, IReadOnlyList<MallState?> states, SimClock clock, Func<int, int, double, int> minuteOf, Action<OutsideShopperEvent> report)
{
    /// <summary>Numbers stay below this.</summary>
    public const int IdWrap = 1 << 28;
    public const int StayMinutes = 30;
    /// <summary>Even who takes longest of those who come is there before the malls close.</summary>
    private const int LastMinute = Shared.ShopToMinute - (int)ShopSpecs.MaxTripMinutes;
    private const int MinutesPerDay = 1440;

    private enum Where : byte { Coming, Inside, Leaving }

    private sealed class Shopper
    {
        public int Mall;
        public Where Where;
        public ShopMode By;
        public bool Flown;
    }

    private readonly Dictionary<int, Shopper> _shoppers = [];
    private readonly List<(int Mall, bool Flown)>[] _setOut = Buckets<(int, bool)>();
    private readonly List<int>[] _leave = Buckets<int>();
    private int _next;

    private static List<T>[] Buckets<T>() => [.. Enumerable.Range(0, MinutesPerDay).Select(_ => new List<T>())];

    /// <summary>Whether planes land just now. While they do not, nobody who was to fly in comes.</summary>
    public bool Flying { get; set; }
    /// <summary>People who are still to fly in today.</summary>
    public int StillToLand { get; private set; }

    /// <summary>People from outside who are in the city, or on their way there or back.</summary>
    public int Count => _shoppers.Count;

    /// <summary>How long the way from outside to a mall takes just now, by the way somebody would choose; endless when there is none.</summary>
    public void Measured(int mall, float minutes) => states[mall]!.OutsideMinutes = minutes;

    /// <summary>The same from the airport.</summary>
    public void MeasuredFlight(int mall, float minutes) => states[mall]!.FlightMinutes = minutes;

    /// <summary>People a mall of this level gets from outside on a day, when the way takes so long.</summary>
    public static int Expected(int level, float minutes) => (int)MathF.Round(ShopSpecs.CustomersNeeded(level) * ShopSpecs.Nearness(minutes));

    /// <summary>Midnight: how many are to come to each mall, by how long the way took at noon.</summary>
    /// <param name="seats">How many can fly in; where more would like to, every mall gets its share of them.</param>
    public void PlanDay(IReadOnlyList<int> malls, int day, int seats = 0)
    {
        var fliers = 0;
        foreach (var mall in malls)
        {
            if (states[mall] is not { } s) continue;
            var open = ShopRules.IsOpen(buildings, mall);
            s.OutsidePlanned = open ? Expected(buildings.Level(mall), s.OutsideMinutes) : 0;
            fliers += s.FlownPlanned = open && seats > 0 ? Expected(buildings.Level(mall), s.FlightMinutes) : 0;
        }
        if (fliers > seats)
        {
            // each up to its share of all so far, so that not one seat is lost to rounding
            long asked = 0, given = 0;
            foreach (var mall in malls)
            {
                if (states[mall] is not { } s) continue;
                asked += s.FlownPlanned;
                given += s.FlownPlanned = (int)(asked * seats / fliers - given);
            }
        }
        Schedule(malls, day);
    }

    /// <summary>Tells everybody who is to come today when to set out, without dice.</summary>
    /// <param name="fromMinute">Whoever would have set out before is taken to have done so already.</param>
    public void Schedule(IReadOnlyList<int> malls, int day, int fromMinute = 0)
    {
        foreach (var list in _setOut) list.Clear();
        StillToLand = 0;
        foreach (var mall in malls)
        {
            for (var i = 0; i < (states[mall]?.OutsidePlanned ?? 0); i++)
                if (minuteOf(Shared.ShopFromMinute, LastMinute, Turns.Of(i + mall * 131L + day * 7919L)) is var minute && minute >= fromMinute) _setOut[minute].Add((mall, false));
            for (var i = 0; i < (states[mall]?.FlownPlanned ?? 0); i++)
            {
                var lands = PortSpecs.LandsFrom + (int)(Turns.Other(i + mall * 131L + day * 7919L) * (PortSpecs.LandsTo - PortSpecs.LandsFrom));
                if (lands < fromMinute) continue;
                _setOut[lands].Add((mall, true));
                StillToLand++;
            }
        }
    }

    /// <summary>Whoever is due this minute sets out, or has seen enough and goes home.</summary>
    public void Minute(int minute)
    {
        foreach (var (mall, flown) in _setOut[minute])
        {
            if (flown) StillToLand--;
            if (flown && !Flying) continue;
            // it may have been pulled down since midnight, and its number be another building's
            if (states.ElementAtOrDefault(mall) is null || !ShopRules.IsMall(buildings.Lot(mall)) || !ShopRules.IsOpen(buildings, mall)) continue;
            while (_shoppers.ContainsKey(_next)) _next = (_next + 1) % IdWrap;
            var id = _next;
            _next = (_next + 1) % IdWrap;
            _shoppers[id] = new() { Mall = mall, Flown = flown };
            report(new OutsiderSetsOut(id, mall, Home: false, flown));
        }
        _setOut[minute].Clear();
        foreach (var id in _leave[minute])
            if (_shoppers.TryGetValue(id, out var s) && s.Where == Where.Inside) GoHome(id, s);
        _leave[minute].Clear();
    }

    /// <summary>The mall somebody is on the way to, or a number below 0.</summary>
    public int BoundFor(int shopper) => _shoppers.TryGetValue(shopper, out var s) && s.Where == Where.Coming ? s.Mall : -1;

    /// <summary>Somebody goes this way, for now.</summary>
    public void GoesBy(int shopper, ShopMode by)
    {
        if (_shoppers.TryGetValue(shopper, out var s) && s.Where == Where.Coming) s.By = by;
    }

    /// <summary>A trip there or back is over. Whoever finds something to buy stays for a while; whoever does not turns round at once.</summary>
    public void TripEnded(int shopper, bool failed)
    {
        if (!_shoppers.TryGetValue(shopper, out var s) || s.Where == Where.Inside) return;
        if (s.Where == Where.Leaving || failed || s.Mall < 0 || buildings.Abandoned(s.Mall))
        {
            _shoppers.Remove(shopper);
            if (s is { Where: Where.Coming, Mall: >= 0 }) report(new OutsiderCame(shopper, s.Mall, s.By, MallVisit.Gone, s.Flown));
            return;
        }
        var state = states[s.Mall]!;
        var found = state.Stock > 0 ? MallVisit.Served : MallVisit.Empty;
        if (found == MallVisit.Served)
        {
            state.Stock--;
            state.OutsideBy[(int)s.By]++;
            if (s.Flown) state.Flown++;
        }
        else state.EmptyToday++;
        s.Where = Where.Inside;
        report(new OutsiderCame(shopper, s.Mall, s.By, found, s.Flown));
        if (found == MallVisit.Empty) GoHome(shopper, s);
        else _leave[(clock.MinuteOfDay + StayMinutes) % MinutesPerDay].Add(shopper);
    }

    /// <summary>A mall is about to be pulled down: nobody else sets out for it, and those inside go home while there is a door to leave by.</summary>
    public void MallGone(int mall)
    {
        foreach (var list in _setOut)
        {
            StillToLand -= list.Count(s => s.Mall == mall && s.Flown);
            list.RemoveAll(s => s.Mall == mall);
        }
        foreach (var (id, s) in _shoppers.Where(s => s.Value.Mall == mall).ToList())
            if (s.Where == Where.Inside) GoHome(id, s);
            else if (s.Where == Where.Coming) s.Mall = -1;
    }

    /// <summary>Whether somebody has not been given up yet: they are on the way there or back, or inside.</summary>
    public bool IsAbout(int shopper) => _shoppers.ContainsKey(shopper);

    private void GoHome(int id, Shopper s)
    {
        s.Where = Where.Leaving;
        report(new OutsiderSetsOut(id, s.Mall, Home: true, s.Flown));
    }
}
