namespace OpenCity.Sim;

/// <summary>The two landmarks of the first stage: the night market, where people go of an evening, and the wholesale market, which fills the malls before dawn.</summary>
public sealed partial class SimWorld
{
    private const int MarketStage = 0;

    // ---- the night market ----

    /// <summary>The night market, as long as it has power, water and a street; null otherwise.</summary>
    public Building? OpenNightMarket => LandmarkOf(MarketStage) is { Kind: BuildingKind.NightMarket, HasUtilities: true, AccessCell: >= 0 } b ? b : null;

    private bool IsNightMarket(int id) => id >= 0 && id < Buildings.Count && Buildings[id] is { Kind: BuildingKind.NightMarket };

    private bool IsNear(int home, int block, bool carFree) => CellOf(home) is >= 0 and var door && ShopMinutes(BlockOf(door), block, carFree && !NeedsParking) <= ShopSpecs.MaxTripMinutes;

    /// <summary>Somebody would like to go to the night market: they set out unless it takes too long just now, or there is no space for the car.</summary>
    private void SendToNightMarket(WantsToShop who)
    {
        if (OpenNightMarket is not { } market) return;
        var o = Weigh(new(who.Resident, People.Token(who.Resident), who.Home, market.Id, KindCar, Commute: false, who.CarFree, RememberedDrive: 0), Traffic.Paths, live: true);
        if (o.NoWayOut) return;
        if (CalendarMinutes(o.Trip.Seconds) <= ShopSpecs.MaxTripMinutes) Life.GoShopping(who.Resident, market.Id);
        else if (o.NoSpace) KeptAway(who.Resident, who.Home, market.Id);
    }

    /// <summary>At the entrance: in while it is open and there is room, home again otherwise.</summary>
    private void ArriveAtNightMarket(ReachedMall visit)
    {
        var market = Buildings[visit.Mall]!;
        if (OpenNightMarket is null || Clock.MinuteOfDay is < MarketSpecs.NightFrom or >= MarketSpecs.NightLastEntry || market.CustomersToday >= MarketSpecs.NightGuests)
        {
            market.EmptyToday++;
            Life.LeaveMall(visit.Resident);
            return;
        }
        market.CustomersToday++;
        market.ArrivedBy[(int)visit.By]++;
        Life.StayAtMall(visit.Resident, ResidentSpecs.NightStayMinutes);
    }

    /// <summary>How many are at the night market right now.</summary>
    public int NightGuestsNow => LandmarkOf(MarketStage) is { Kind: BuildingKind.NightMarket } b ? Life.ShoppersIn(b.Id) : 0;

    private void NightMarketMinute(int minute)
    {
        // the lights are out: whoever is there goes home
        if (minute >= MarketSpecs.NightFrom && LandmarkOf(MarketStage) is { Kind: BuildingKind.NightMarket, HasUtilities: false } dark) Life.LeaveMalls(dark.Id);
    }

    /// <summary>Midnight: the night is over. Returns what its guests paid.</summary>
    private static long CloseNight(Building market)
    {
        var s = market.MallState;
        var guests = s.CustomersToday;
        (s.ArrivedBy, s.ArrivedByYesterday) = (s.ArrivedByYesterday, s.ArrivedBy);
        Array.Clear(s.ArrivedBy);
        (s.EmptyYesterday, s.EmptyToday) = (s.EmptyToday, 0);
        s.CustomersToday = 0;
        return (long)guests * MarketSpecs.PerGuest;
    }

    /// <summary>How many a night would go to a night market here, going by who lives in the city now.</summary>
    public int NightGuestsAt(Int2 lot)
    {
        if (AccessFor(lot, BuildingKind.NightMarket) is not (>= 0 and var road)) return 0;
        long people = 0;
        foreach (var b in Buildings)
            if (b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false, Occupants: > 0 } && IsNear(b.Id, BlockOf(road), carFree: false)) people += b.Occupants;
        return (int)Math.Min(MarketSpecs.NightGuests, people / ResidentSpecs.NightTurnDays);
    }

    /// <summary>How many a night there would be if nobody had it too far.</summary>
    public int MostNightGuests => Math.Min(MarketSpecs.NightGuests, Population / ResidentSpecs.NightTurnDays);

    /// <summary>The apartments one level short of the last that lack nothing but people around, and would have enough with a night market here.</summary>
    public List<Building> LiftedByNightMarket(Int2 lot)
    {
        var guests = NightGuestsAt(lot);
        return [.. Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false } && Bustle.Reaches(lot, Specs.Size(BuildingKind.NightMarket), b.Cell)
            && UpgradeNeeds(b).HasFlag(UpgradeNeed.Bustle) && BustleAt(b.Cell) + guests >= Tuning.BustleNeeded).Select(b => b!)];
    }

    // ---- the wholesale market ----

    /// <summary>The goods and lorries of the wholesale market. There is nothing in it in a city without one.</summary>
    public Wholesale WholesaleGoods { get; }

    /// <summary>The wholesale market, as long as it has power, water and a street that lorries get to; null otherwise.</summary>
    public Building? OpenWholesale => LandmarkOf(MarketStage) is { Kind: BuildingKind.WholesaleMarket, HasUtilities: true } b && Doors.ForCars(b.Doors).Length > 0 ? b : null;

    private Doorway[] OpenWholesaleDoors => LandmarkOf(MarketStage) is { Kind: BuildingKind.WholesaleMarket } b ? Doors.ForCars(b.Doors) : [];

    /// <summary>Whether it is night and the malls leave it to the wholesale market to fill them up.</summary>
    private bool WaitsForMarket => _restocking.Bulk && (Clock.MinuteOfDay is < MarketSpecs.PaidUntil or >= Shared.ShopToMinute);

    /// <summary>Whether logistics parks keep goods back for the wholesale market at this hour.</summary>
    private bool KeepsForMarket => Clock.MinuteOfDay is < MarketSpecs.BuysTo or >= MarketSpecs.KeptFrom && OpenWholesale is not null;

    /// <summary>Shares a mall holds when full, in this city as it is now.</summary>
    public int StockCapOf(Building mall) => _restocking.CapOf(mall.Level);

    private void WholesaleMinute(int minute)
    {
        if (OpenWholesale is not { } hall)
        {
            _restocking.Bulk = false;
            return;
        }
        _restocking.Bulk = true;
        if (minute == MarketSpecs.BuysFrom) WholesaleGoods.NightFalls(_malls.Standing);
        if (WholesaleGoods.Buys(minute)) BuyGoods(hall, minute);
        if (minute >= MarketSpecs.SendsFrom) TakeGoodsRound(hall);
    }

    /// <summary>Goods for the hall come from wherever they are there soonest, like those the malls order.</summary>
    private void BuyGoods(Building hall, int minute)
    {
        var doors = Doors.ForCars(hall.Doors);
        while (WholesaleGoods.Buys(minute))
        {
            var outside = AskForGoods(doors, hall.Id);
            if (_restocking.Quickest(outside, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_parkOffers)) is not { } from) return;
            var load = WholesaleGoods.Buy(hall.Id, from, from.To >= 0 ? from.To : doors[0].Cell);
            if (load.Park >= 0)
            {
                var park = Buildings[load.Park]!;
                NoteFreightSent(park, load.Free);
                _freight.Lend(park.Id, LentTo(load.Trip.Owner.Id));
            }
            NoteRail(load);
            Dispatch(load.Trip);
        }
    }

    /// <summary>The number that <see cref="FreightDesk"/> knows a lorry by that a park has lent to the wholesale market: those for malls count up from 0.</summary>
    private static int LentTo(int trip) => ~trip;

    private void TakeGoodsRound(Building hall)
    {
        var doors = Doors.ForCars(hall.Doors);
        for (var i = 0; i < MarketSpecs.LeavePerMinute && WholesaleGoods.Next() is var (id, shares); i++)
        {
            var (at, to) = UnloadsAt(Buildings[id]!);
            var way = at < 0 ? default : Traffic.Paths.Quickest(doors, to);
            if (at < 0 || !float.IsFinite(way.Seconds) || way.To.Cell < 0)
            {
                WholesaleGoods.GiveUp(id);
                continue;
            }
            if (at != id) Buildings[at]!.ServiceState.LoadsToday++;
            Dispatch(WholesaleGoods.Send(hall.Id, id, shares, way.From.Cell, way.To.Cell) with { ToLot = at });
        }
    }

    private void OnMarketLorry(int id, bool failed, float travel, int at)
    {
        if (WholesaleGoods.Finish(id, failed, travel) is not { } trip) return;
        var ratio = trip.Took / trip.Free;
        var hall = LandmarkOf(MarketStage)?.Id ?? HaulEnded.Outside;
        if (trip.Mall < 0)
        {
            OnHaulEnded(new(trip.Park >= 0 ? trip.Park : HaulEnded.Outside, hall, trip.From, trip.To, trip.Free, trip.Took, failed));
            if (trip.Gate >= 0) _restocking.CameIn(trip.Gate, ratio);
            if (trip.Park < 0) return;
            _freight.Returned(LentTo(id), trip.Took, delivered: !failed);
            if (Buildings.ElementAtOrDefault(trip.Park) is not { Industry: IndustryKind.Logistics } park || park.Seed != trip.Seed) return;
            NoteFreightDone(park, failed, trip.Took);
            park.LastDeliveryRatio = ratio;
            return;
        }
        if (trip.CalledOff) return;
        OnHaulEnded(new(hall, trip.Mall, trip.From, trip.To, trip.Free, trip.Took, failed));
        Unloaded(trip.Mall, at, failed, lost => WholesaleGoods.Unloaded(trip, lost));
    }

    public int MallsInUse => Buildings.Count(b => b is { IsMall: true, Abandoned: false });

    /// <summary>Malls in use that lorries from a wholesale market here would get to, and how many game minutes one of them is away on average.</summary>
    public (int Malls, float Minutes) WholesaleReach(Int2 lot)
    {
        var from = Doors.ForCars(DoorsAt(lot, BuildingKind.WholesaleMarket));
        var (count, sum) = (0, 0f);
        if (from.Length == 0) return default;
        foreach (var b in Buildings)
        {
            if (b is not { IsMall: true, Abandoned: false } || UnloadsAt(b) is not { Lot: >= 0 } to) continue;
            var seconds = Traffic.Paths.Seconds(from, to.Doors);
            if (!float.IsFinite(seconds)) continue;
            count++;
            sum += CalendarMinutes(seconds);
        }
        return (count, count > 0 ? sum / count : 0);
    }

    // ---- saves ----

    internal void CaptureMarkets(SaveGame.Data d)
    {
        (d.LastNightMarket, d.LastWholesale) = (Budget.LastNightMarket, Budget.LastWholesale);
        if (LandmarkOf(MarketStage) is { Kind: BuildingKind.WholesaleMarket }) d.Wholesale = WholesaleGoods.Capture();
    }

    private void RestoreMarkets(SaveGame.Data d)
    {
        (Budget.LastNightMarket, Budget.LastWholesale) = (d.LastNightMarket, d.LastWholesale);
        _restocking.Bulk = OpenWholesale is not null;
        if (d.Wholesale is { } hall && LandmarkOf(MarketStage) is { Kind: BuildingKind.WholesaleMarket }) WholesaleGoods.Restore(hall);
    }
}
