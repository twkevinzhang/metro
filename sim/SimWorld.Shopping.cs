namespace OpenCity.Sim;

/// <summary>Which mall people pick, and what each mall makes of its customers.</summary>
public sealed partial class SimWorld
{
    /// <summary>Malls that stand, refreshed every city step.</summary>
    private readonly List<int> _malls = [];
    private float[] _pull = [];

    /// <inheritdoc cref="ResidentLife.PlanShopping"/>
    private void PlanShopping(int fromMinute = 0)
    {
        (_turnedToday, _turnedYesterday) = (_turnedYesterday, _turnedToday);
        Array.Clear(_turnedToday);
        Life.PlanShopping(fromMinute);
    }

    /// <summary>Somebody would like to go shopping: finds them a mall and keeps them a place there.</summary>
    private void SendShopping(WantsToShop who)
    {
        var mall = PickMall(who.Home, who.CarFree);
        if (mall >= 0) Buildings[mall]!.CustomersBound++;
        Life.GoShopping(who.Resident, mall);
    }

    /// <summary>Open for customers: supplied, staffed and on a street.</summary>
    private static bool IsOpen(Building b) => !b.Abandoned && b.HasUtilities && b.Occupants > 0 && b.AccessCell >= 0;

    private static bool IsFull(Building mall) => mall.CustomersBound >= CommerceSpecs.CustomersNeeded(mall.Level) * CommerceSpecs.FullRate;

    /// <summary>Draws a mall for somebody setting out from home, the big and near ones more often; -1 when all are full or too far.</summary>
    private int PickMall(int from, bool carFree)
    {
        var door = CellOf(from);
        if (door < 0 || _malls.Count == 0) return -1;
        if (_pull.Length < _malls.Count) _pull = new float[_malls.Count * 2];
        var home = BlockOf(door);
        float total = 0;
        for (var i = 0; i < _malls.Count; i++)
            total += _pull[i] = Buildings[_malls[i]] is { IsMall: true } b && IsOpen(b) && !IsFull(b)
                ? CommerceSpecs.Pull(b.Capacity, ShopMinutes(home, BlockOf(b.AccessCell), carFree)) : 0;
        if (total <= 0)
        {
            if (_malls.Exists(id => Buildings[id] is { IsMall: true } b && IsOpen(b) && CommerceSpecs.Pull(b.Capacity, ShopMinutes(home, BlockOf(b.AccessCell), carFree)) > 0)) _turnedToday[carFree ? home + BlockCount : home]++;
            return -1;
        }
        var at = (float)(Rng.NextDouble() * total);
        var last = -1;
        for (var i = 0; i < _malls.Count; i++)
        {
            if (_pull[i] <= 0) continue;
            last = _malls[i];
            if ((at -= _pull[i]) < 0) break;
        }
        return last;
    }

    /// <summary>A customer never got there: somebody else may have the place.</summary>
    private void MissMall(int id)
    {
        if (id >= 0 && Buildings[id] is { CustomersBound: > 0 } mall) mall.CustomersBound--;
    }

    private void ArriveAtMall(ReachedMall visit)
    {
        var mall = visit.Mall >= 0 ? Buildings[visit.Mall] : null;
        if (mall is null || mall.Abandoned)
        {
            Life.LeaveMall(visit.Resident);
            return;
        }
        if (mall.Stock <= 0)
        {
            mall.EmptyToday++;
            if (mall.CustomersBound > 0) mall.CustomersBound--;
            Life.LeaveMall(visit.Resident);
            return;
        }
        mall.Stock--;
        mall.CustomersToday++;
        mall.ArrivedBy[(int)visit.By]++;
        Life.StayAtMall(visit.Resident);
    }

    /// <summary>Customers over the last full days against what it needs, 1 = just enough; a mall without a full day yet counts as even.</summary>
    public static float CustomerRate(Building mall) =>
        mall.RecentCustomers.Length == 0 ? 1 : (float)mall.RecentCustomers.Average() / CommerceSpecs.CustomersNeeded(mall.Level);

    /// <summary>Too few customers for days: the mall gives up a level and the staff it no longer needs, and the smallest one closes.</summary>
    private void ReviewMall(Building mall)
    {
        if (mall.Grace > 0)
        {
            mall.Grace--;
            return;
        }
        mall.WeakDays = CustomerRate(mall) < CommerceSpecs.WeakRate ? mall.WeakDays + 1 : 0;
        if (mall.WeakDays < CommerceSpecs.WeakDaysToShrink || Rng.NextDouble() >= CommerceSpecs.ShrinkChance) return;
        if (mall.Level == 1)
        {
            mall.Exit = ExitReason.Customers;
            Abandon(mall);
            return;
        }
        mall.Level--;
        MallResized(mall, mall.Level + 1);
        mall.Stock = CommerceSpecs.StockCap(mall.Level);
        (mall.Grace, mall.WeakDays) = (CommerceSpecs.GraceDays, 0);
        Life.LayOff(mall.Id, keep: mall.Capacity);
        CityVersion++;
    }

    /// <summary>At midnight: the day's customers go into the books. False when it was not open all day, which then does not count.</summary>
    private static bool CloseTheTill(Building mall)
    {
        var full = mall.OpenAllDay;
        if (full) mall.RecentCustomers = [mall.CustomersToday, .. mall.RecentCustomers.Take(2)];
        mall.OpenAllDay = IsOpen(mall);
        (mall.ArrivedBy, mall.ArrivedByYesterday) = (mall.ArrivedByYesterday, mall.ArrivedBy);
        Array.Clear(mall.ArrivedBy);
        (mall.EmptyYesterday, mall.EmptyToday) = (mall.EmptyToday, 0);
        mall.RecentOutsideLoads = [mall.OutsideLoadsToday, .. mall.RecentOutsideLoads.Take(2)];
        mall.RecentParkLoads = [mall.ParkLoadsToday, .. mall.RecentParkLoads.Take(2)];
        mall.OutsideLoadsToday = mall.ParkLoadsToday = 0;
        mall.CustomersToday = mall.CustomersBound = 0;
        return full;
    }

    private static void RestoreMall(Building b, SaveGame.MallData d)
    {
        b.RecentCustomers = [.. d.Recent.Take(3)];
        if (d.Today.Length == 3) b.ArrivedBy = [.. d.Today];
        if (d.Yesterday.Length == 3) b.ArrivedByYesterday = [.. d.Yesterday];
        b.CustomersToday = b.CustomersBound = b.ArrivedBy.Sum();
        (b.OpenAllDay, b.Grace, b.WeakDays) = (d.OpenAllDay, d.Grace, d.WeakDays);
        if (d.Stock is { } stock) b.Stock = Math.Clamp(stock, 0, CommerceSpecs.StockCap(b.Level));
        if (d.Empty is [var today, var yesterday]) (b.EmptyToday, b.EmptyYesterday) = (today, yesterday);
        if (d.Loads is { Length: 8 } l)
        {   // a day without a record loads as a day with no lorries
            (b.OutsideLoadsToday, b.ParkLoadsToday) = (l[0], l[1]);
            b.RecentOutsideLoads = [.. l[2..5]];
            b.RecentParkLoads = [.. l[5..8]];
        }
    }
}
