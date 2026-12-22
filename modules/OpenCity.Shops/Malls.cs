namespace OpenCity.Sim;

/// <summary>What a customer finds on reaching a mall: something to buy, empty shelves, or no mall in business.</summary>
public enum MallVisit : byte { Served, Empty, Gone }

/// <summary>What becomes of a mall after a day: it stays as it is, gives up a level, or closes for good.</summary>
public enum MallVerdict : byte { Keep, Shrink, Close }

/// <summary>Which mall people pick, and what each mall makes of its customers.</summary>
/// <param name="states">What is kept about each mall, by building number.</param>
/// <param name="carFreePercent">How many in a hundred people have no car.</param>
public sealed partial class Malls(IBuildings buildings, IReadOnlyList<MallState?> states, ShopMap map, int carFreePercent)
{
    /// <summary>Malls that stand, as of the last count. One may since have gone, and its number been given to something else.</summary>
    private readonly List<int> _standing = [];
    private float[] _pull = [];

    /// <summary>Starts a fresh count of the malls that stand; each has to be <see cref="Add"/>ed again.</summary>
    public void Clear() => _standing.Clear();

    /// <summary>Counts a mall that is not derelict. People looking for one go through them in this order.</summary>
    public void Add(int mall) => _standing.Add(mall);

    /// <summary>How much the city wants malls, for the player to see: shoppers there is no mall for yet. -1..1 before taxes come off.</summary>
    /// <param name="customersNeeded">By all malls that stand.</param>
    /// <param name="taxPressure">What the tax on shops takes off demand; less than nothing when it is low.</param>
    public static float Demand(int population, int customersNeeded, float taxPressure) =>
        Math.Clamp((population * ShopSpecs.ShopperShare - customersNeeded) / (ShopSpecs.KeenShoppers + population * ShopSpecs.KeenShoppersPerResident), -1, 1) - taxPressure;

    // ---- customers ----

    /// <summary>Draws a mall for somebody setting out from home, the big and near ones more often, and keeps them a place there; -1 when all are full or too far. The dice are only thrown when there is one to go to.</summary>
    /// <param name="door">The road cell at their home, -1 for none.</param>
    public int Pick(int door, bool carFree, Random dice)
    {
        if (door < 0 || _standing.Count == 0) return -1;
        if (_pull.Length < _standing.Count) _pull = new float[_standing.Count * 2];
        var home = map.BlockOf(door);
        float total = 0;
        for (var i = 0; i < _standing.Count; i++)
            total += _pull[i] = IsOpenMall(_standing[i]) && !IsFull(_standing[i]) ? PullOn(home, _standing[i], carFree) : 0;
        if (total <= 0)
        {
            foreach (var id in _standing)
            {
                if (!IsOpenMall(id) || PullOn(home, id, carFree) <= 0) continue;
                _turnedToday[carFree ? home + map.Blocks : home]++;
                break;
            }
            return -1;
        }
        var at = (float)(dice.NextDouble() * total);
        var last = -1;
        for (var i = 0; i < _standing.Count; i++)
        {
            if (_pull[i] <= 0) continue;
            last = _standing[i];
            if ((at -= _pull[i]) < 0) break;
        }
        if (last >= 0) states[last]!.CustomersBound++;
        return last;
    }

    private bool IsOpenMall(int id) => buildings.Exists(id) && ShopRules.IsMall(buildings.Lot(id)) && ShopRules.IsOpen(buildings, id);

    private bool IsFull(int mall) => states[mall]!.CustomersBound >= ShopSpecs.CustomersNeeded(buildings.Level(mall)) * ShopSpecs.FullRate;

    private float PullOn(int homeBlock, int mall, bool carFree) =>
        ShopSpecs.Pull(buildings.Capacity(mall), map.Minutes(homeBlock, map.BlockOf(buildings.Lot(mall).AccessCell), carFree));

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

    // ---- midnight ----

    /// <summary>Customers over the last full days against what a mall of this level needs, 1 = just enough; one without a full day yet counts as even.</summary>
    public static float CustomerRate(MallState mall, int level) =>
        mall.RecentCustomers.Length == 0 ? 1 : (float)mall.RecentCustomers.Average() / ShopSpecs.CustomersNeeded(level);

    /// <summary>The day's customers go into the books. False when the mall was not open all day, which then does not count.</summary>
    public bool CloseDay(int mall)
    {
        var s = states[mall]!;
        var full = s.OpenAllDay;
        if (full) s.RecentCustomers = [s.CustomersToday, .. s.RecentCustomers.Take(MallState.RecentDays - 1)];
        s.OpenAllDay = ShopRules.IsOpen(buildings, mall);
        (s.ArrivedBy, s.ArrivedByYesterday) = (s.ArrivedByYesterday, s.ArrivedBy);
        Array.Clear(s.ArrivedBy);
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
        Resized(mall, level + 1);
        var s = states[mall]!;
        s.Stock = ShopSpecs.StockCap(level);
        (s.Grace, s.WeakDays) = (MallState.GraceDays, 0);
    }
}
