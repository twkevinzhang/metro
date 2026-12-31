namespace OpenCity.Sim;

/// <summary>What a customer finds on reaching a mall: something to buy, empty shelves, or no mall in business.</summary>
public enum MallVisit : byte { Served, Empty, Gone }

/// <summary>What becomes of a mall after a day: it stays as it is, gives up a level, or closes for good.</summary>
public enum MallVerdict : byte { Keep, Shrink, Close }

/// <summary>How many people come to each mall, and what it makes of them.</summary>
/// <param name="states">What is kept about each mall, by building number.</param>
/// <param name="carFreePercent">How many in a hundred people have no car.</param>
public sealed partial class Malls(IBuildings buildings, IReadOnlyList<MallState?> states, ShopMap map, int carFreePercent)
{
    /// <summary>Malls that stand, as of the last count. One may since have gone, and its number been given to something else.</summary>
    private readonly List<int> _standing = [];

    /// <summary>Starts a fresh count of the malls that stand; each has to be <see cref="Add"/>ed again.</summary>
    public void Clear() => _standing.Clear();

    /// <summary>The malls that stand, by building number.</summary>
    public IReadOnlyList<int> Standing => _standing;

    /// <summary>Counts a mall that is not derelict.</summary>
    public void Add(int mall) => _standing.Add(mall);

    /// <summary>How much the city wants malls, for the player to see: how many more its people could staff, about a quarter of them at most. -1..1.</summary>
    /// <param name="customersNeeded">By all malls that stand.</param>
    public static float Demand(int population, int customersNeeded) => Math.Clamp(UncappedDemand(population, customersNeeded), -1, 1);

    /// <summary><see cref="Demand"/> before it is capped, to tell what moves it.</summary>
    public static float UncappedDemand(int population, int customersNeeded) =>
        (population * ShopSpecs.ShopperShare - customersNeeded) / (ShopSpecs.KeenShoppers + population * ShopSpecs.KeenShoppersPerResident);

    // ---- customers ----

    /// <summary>How near each of the malls that stand is to a home: 1 = next door, 0 = too far or no way there.</summary>
    /// <param name="door">The road cell at the home, -1 for none.</param>
    public float[] NearnessFrom(int door, bool carFree)
    {
        var near = new float[_standing.Count];
        if (door < 0) return near;
        for (var i = 0; i < near.Length; i++) near[i] = NearnessTo(map.BlockOf(door), _standing[i], carFree);
        return near;
    }

    /// <summary>Keeps a place for somebody setting out from home: at this mall, or at the next one in reach when it is full or closed. Returns which, or -1.</summary>
    /// <param name="door">The road cell at their home, -1 for none.</param>
    /// <param name="comes">Whether they could get to a mall just now, for cities where that takes a space for the car.</param>
    public int Admit(int mall, int door, bool carFree, Func<int, bool>? comes = null)
    {
        if (door < 0) return -1;
        if (Takes(mall)) return Bound(mall);
        var after = _standing.IndexOf(mall);
        for (var i = 1; i <= _standing.Count; i++)
            if (_standing[(after + i) % _standing.Count] is var other && Takes(other)) return Bound(other);
        return -1;

        bool Takes(int m) => Admits(m, door, carFree) && comes?.Invoke(m) != false;
    }

    private bool Admits(int mall, int door, bool carFree) => IsOpenMall(mall) && !IsFull(mall) && NearnessTo(map.BlockOf(door), mall, carFree) > 0;

    private int Bound(int mall)
    {
        states[mall]!.CustomersBound++;
        return mall;
    }

    private bool IsOpenMall(int id) => buildings.Exists(id) && ShopRules.IsMall(buildings.Lot(id)) && ShopRules.IsOpen(buildings, id);

    private bool IsFull(int mall) => states[mall]!.CustomersBound >= ShopSpecs.CustomersNeeded(buildings.Level(mall)) * ShopSpecs.FullRate;

    private float NearnessTo(int homeBlock, int mall, bool carFree) => !buildings.Exists(mall) || buildings.Lot(mall).AccessCell is not (>= 0 and var door) ? 0
        : ShopSpecs.Nearness(map.Minutes(homeBlock, map.BlockOf(door), carFree));

    /// <summary>A customer never got there: somebody else may have the place.</summary>
    public void Miss(int mall)
    {
        if (mall >= 0 && states[mall] is { CustomersBound: > 0 } state) state.CustomersBound--;
    }

    /// <summary>A customer is at the door.</summary>
    /// <param name="mall">-1 when it was demolished while they were on their way.</param>
    public MallVisit Arrive(int mall, ShopMode by)
    {
        if (mall < 0 || states[mall] is not { } state || buildings.Abandoned(mall)) return MallVisit.Gone;
        if (state.Stock <= 0)
        {
            state.EmptyToday++;
            if (state.CustomersBound > 0) state.CustomersBound--;
            return MallVisit.Empty;
        }
        state.Stock--;
        state.CustomersToday++;
        state.ArrivedBy[(int)by]++;
        return MallVisit.Served;
    }

    // ---- people who work here and live outside, on their way home ----

    /// <summary>Keeps a place for one of them: at this mall, or the next one that has any and that they could get to. Returns which, or -1. They take no resident's place: each mall has as many for them as it needs customers.</summary>
    public int AdmitAfterWork(int mall, Func<int, bool> comes)
    {
        var first = Math.Max(0, _standing.IndexOf(mall));
        for (var i = 0; i < _standing.Count; i++)
        {
            var m = _standing[(first + i) % _standing.Count];
            if (!IsOpenMall(m) || states[m]!.AfterWorkBound >= ShopSpecs.CustomersNeeded(buildings.Level(m)) || !comes(m)) continue;
            states[m]!.AfterWorkBound++;
            return m;
        }
        return -1;
    }

    /// <inheritdoc cref="Miss"/>
    public void MissAfterWork(int mall)
    {
        if (mall >= 0 && states[mall] is { AfterWorkBound: > 0 } state) state.AfterWorkBound--;
    }

    /// <summary>One of them is at the door; they count among the people from outside.</summary>
    /// <inheritdoc cref="Arrive"/>
    public MallVisit ArriveAfterWork(int mall, ShopMode by)
    {
        if (mall < 0 || states[mall] is not { } state || buildings.Abandoned(mall)) return MallVisit.Gone;
        if (state.Stock <= 0)
        {
            state.EmptyToday++;
            MissAfterWork(mall);
            return MallVisit.Empty;
        }
        state.Stock--;
        state.OutsideBy[(int)by]++;
        state.AfterWork++;
        return MallVisit.Served;
    }

    // ---- midnight ----

    /// <summary>Customers over the last full days against what a mall of this level needs, 1 = just enough; one without a full day yet counts as even.</summary>
    public static float CustomerRate(MallState mall, int level) =>
        mall.RecentCustomers.Length == 0 ? 1 : (float)mall.RecentCustomers.Average() / ShopSpecs.CustomersNeeded(level);

    /// <summary>The day's customers go into the books. False when the mall was not open all day, which then does not count.</summary>
    public bool CloseDay(int mall)
    {
        var s = states[mall]!;
        var full = s.OpenAllDay;
        if (full) s.RecentCustomers = [s.CustomersToday + s.OutsideBy.Sum(), .. s.RecentCustomers.Take(MallState.RecentDays - 1)];
        s.OpenAllDay = ShopRules.IsOpen(buildings, mall);
        (s.ArrivedBy, s.ArrivedByYesterday) = (s.ArrivedByYesterday, s.ArrivedBy);
        Array.Clear(s.ArrivedBy);
        (s.OutsideBy, s.OutsideByYesterday) = (s.OutsideByYesterday, s.OutsideBy);
        Array.Clear(s.OutsideBy);
        s.Flown = 0;
        (s.AfterWorkYesterday, s.AfterWork, s.AfterWorkBound) = (s.AfterWork, 0, 0);
        (s.EmptyYesterday, s.EmptyToday) = (s.EmptyToday, 0);
        s.RecentOutsideLoads = [s.OutsideLoadsToday, .. s.RecentOutsideLoads.Take(MallState.RecentDays - 1)];
        s.RecentParkLoads = [s.ParkLoadsToday, .. s.RecentParkLoads.Take(MallState.RecentDays - 1)];
        s.OutsideLoadsToday = s.ParkLoadsToday = 0;
        s.CustomersToday = s.CustomersBound = 0;
        return full;
    }

    /// <summary>Too few customers for days: the mall gives up a level, and the smallest one closes. The dice are only thrown for a mall whose time is up; whoever takes the level off tells <see cref="Shrunk"/>.</summary>
    public MallVerdict Review(int mall, Random dice)
    {
        var s = states[mall]!;
        if (s.Grace > 0)
        {
            s.Grace--;
            return MallVerdict.Keep;
        }
        var level = buildings.Level(mall);
        s.WeakDays = CustomerRate(s, level) < ShopSpecs.WeakRate ? s.WeakDays + 1 : 0;
        if (s.WeakDays < ShopSpecs.WeakDaysToShrink || dice.NextDouble() >= ShopSpecs.ShrinkChance) return MallVerdict.Keep;
        return level == 1 ? MallVerdict.Close : MallVerdict.Shrink;
    }

    /// <summary>A mall has just gone down a level: it starts over with full shelves and is left in peace for a while.</summary>
    public void Shrunk(int mall)
    {
        var level = buildings.Level(mall);
        var s = states[mall]!;
        s.Stock = ShopSpecs.StockCap(level);
        (s.Grace, s.WeakDays) = (MallState.GraceDays, 0);
    }

    /// <summary>A mall that had closed is in business again: like one that has just shrunk, and the customers it once lacked are forgotten.</summary>
    public void Reopened(int mall)
    {
        Shrunk(mall);
        states[mall]!.RecentCustomers = [];
    }
}
