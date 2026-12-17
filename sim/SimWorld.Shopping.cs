namespace OpenCity.Sim;

/// <summary>Who goes shopping and when, which mall they pick, and what each mall makes of its customers.</summary>
public sealed partial class SimWorld
{
    /// <summary>Malls that stand, refreshed every city step.</summary>
    private readonly List<int> _malls = [];
    private float[] _pull = [];

    /// <summary>At midnight: decides who goes shopping today and when. After loading a save, only from the current minute on.</summary>
    private void PlanShopping(int fromMinute = 0)
    {
        (_turnedToday, _turnedYesterday) = (_turnedYesterday, _turnedToday);
        Array.Clear(_turnedToday);
        var p = People;
        for (var r = 0; r < p.Capacity; r++)
        {
            if (!p.Alive[r] || p.Home[r] < 0) continue;
            var works = p.Job[r] != Residents.None;
            if (Rng.NextDouble() >= (works ? CommerceSpecs.WorkerShopChance : CommerceSpecs.HomebodyShopChance)) continue;
            int from = works ? p.HomeMinute[r] + CommerceSpecs.RestMinutes : CommerceSpecs.ShopFromMinute, to = works ? CommerceSpecs.ShopToMinute : CommerceSpecs.HomebodyToMinute;
            if (from >= to) continue;
            var minute = Rng.Next(from, to);
            if (minute >= fromMinute) _shopBucket[minute].Add(r);
        }
    }

    private void ShoppingMinute(int minute, double now)
    {
        var p = People;
        var shop = _shopBucket[minute];
        foreach (var r in shop)
        {
            if (!p.Alive[r] || p.Home[r] < 0) continue;
            if (p.State[r] == ResidentState.Shop)
            {
                p.State[r] = ResidentState.FromShop;
                StartTrip(r, p.ShopAt[r], p.Home[r], KindCar, now);
            }
            else if (p.State[r] == ResidentState.Home)
            {
                if (PickMall(r) is not (>= 0 and var mall)) continue;
                Buildings[mall]!.CustomersBound++;
                p.ShopAt[r] = mall;
                p.State[r] = ResidentState.ToShop;
                StartTrip(r, p.Home[r], mall, KindCar, now);
            }
            // late home from work: later, then
            else if (p.State[r] is ResidentState.Work or ResidentState.ToHome && minute + CommerceSpecs.RetryMinutes < CommerceSpecs.ShopToMinute)
                _shopBucket[minute + CommerceSpecs.RetryMinutes].Add(r);
        }
        shop.Clear();
    }

    /// <summary>Open for customers: supplied, staffed and on a street.</summary>
    private static bool IsOpen(Building b) => !b.Abandoned && b.HasUtilities && b.Occupants > 0 && b.AccessCell >= 0;

    private static bool IsFull(Building mall) => mall.CustomersBound >= CommerceSpecs.CustomersNeeded(mall.Level) * CommerceSpecs.FullRate;

    /// <summary>Draws a mall for somebody setting out from home, the big and near ones more often; -1 when all are full or too far.</summary>
    private int PickMall(int r)
    {
        var door = CellOf(People.Home[r]);
        if (door < 0 || _malls.Count == 0) return -1;
        if (_pull.Length < _malls.Count) _pull = new float[_malls.Count * 2];
        var home = BlockOf(door);
        var carFree = Residents.CarFree(r);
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

    private void ArriveAtMall(int r, bool failed)
    {
        var p = People;
        var mall = p.ShopAt[r] >= 0 ? Buildings[p.ShopAt[r]] : null;
        if (failed)
        {
            // never got there: somebody else may have the place
            if (mall is { CustomersBound: > 0 }) mall.CustomersBound--;
            p.State[r] = ResidentState.Home;
            return;
        }
        if (mall is null || mall.Abandoned)
        {
            p.State[r] = ResidentState.FromShop;
            StartTrip(r, p.ShopAt[r], p.Home[r], KindCar, Clock.PhysicsSeconds);
            return;
        }
        if (mall.Stock <= 0)
        {
            mall.EmptyToday++;
            if (mall.CustomersBound > 0) mall.CustomersBound--;
            p.State[r] = ResidentState.FromShop;
            StartTrip(r, p.ShopAt[r], p.Home[r], KindCar, Clock.PhysicsSeconds);
            return;
        }
        mall.Stock--;
        mall.CustomersToday++;
        mall.ArrivedBy[(int)p.Ride[r]]++;
        p.State[r] = ResidentState.Shop;
        _shopBucket[(Clock.MinuteOfDay + CommerceSpecs.ShopStayMinutes) % 1440].Add(r);
    }

    /// <summary>A demolished mall: its number may go to another building, which is no business of the people still on their way.</summary>
    private void ForgetMall(int id)
    {
        for (var r = 0; r < People.Capacity; r++)
            if (People.ShopAt[r] == id) People.ShopAt[r] = Residents.None;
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
        for (var r = 0; r < People.Capacity && mall.Occupants > mall.Capacity; r++)
            if (People.Alive[r] && People.Job[r] == mall.Id) QuitJob(r);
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
