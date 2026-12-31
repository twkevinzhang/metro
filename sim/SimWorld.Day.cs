namespace OpenCity.Sim;

/// <summary>Midnight: every building settles its day, and the city its books.</summary>
public sealed partial class SimWorld
{
    /// <summary>How many times the usual upkeep everything but metro and buses costs in a city of this size, before inflation.</summary>
    public double UpkeepBySize => FinanceSpecs.UpkeepFactor(Population);
    /// <summary>How many times dearer upkeep has become since the first day.</summary>
    public double Inflation => FinanceSpecs.Inflation(Clock.Day + 1);
    /// <summary>How many times the usual upkeep everything but metro and buses costs today.</summary>
    public double UpkeepFactor => UpkeepBySize * Inflation;

    /// <summary>On the hour. The one that ends the day is read while the day is settled, before its counts start afresh.</summary>
    private void HourEnds()
    {
        if ((int)Math.Round(Clock.HourOfDay) % 24 is not (> 0 and var hour)) return;
        foreach (var b in Buildings) b?.LastDay.Read(b, hour - 1);
        CountBustle();
        Jams.Read(Roads, Traffic, hour - 1);
        Trips.Hour = (byte)hour;
    }

    private void ReadLastHour()
    {
        foreach (var b in Buildings) b?.LastDay.Read(b, 23, dayEnds: true);
        CountBustle();
        Jams.Read(Roads, Traffic, 23);
    }

    private void DailyStep()
    {
        long income = 0, expense = 0, tickets = 0, outsiders = 0, flown = 0, stolen = 0, unsaved = 0, trade = 0, withheld = 0, upkeep = 0;
        ParkingDaily();
        _wants.CloseDay();
        // the clock says tomorrow already: the day that ends now is paid for at its own prices
        var factor = UpkeepBySize * FinanceSpecs.Inflation(Clock.Day);
        // the event of the day that ends now
        var boost = Crowd.Running is { } show ? EventSpecs.ShopBoost(show.Kind, show.Size, Crowd.Admitted, Crowd.Planned) : 1;
        SafetyDaily();
        EmergencyDaily();
        // those who finish a stage tonight count as schooled from tonight
        Life.SchoolDay(Clock.Day, SchoolsNow);
        RecomputeCivic();
        _parkTonight = Signature is { Kind: BuildingKind.CentralPark, HasUtilities: true } green ? green : null;
        IndustryDaily();
        CountIdleLand();
        Life.CountOutings(ref _wentOut);
        _mood.Cut = ShareCut();
        Life.ShareAtWork(ref _atWork);
        var outingsKnown = !_outingsUnknown;
        _outingsUnknown = false;
        long outPeople = 0, allPeople = 0;
        int staffDue = 0, staffCame = 0;
        var derelicts = new List<Building>();

        for (var bi = 0; bi < Buildings.Count; bi++)
        {
            var b = Buildings[bi];
            if (b is null) continue;
            stolen += b.CivicState.GotAway;
            unsaved += b.CivicState.Unsaved;
            (b.CivicState.GotAway, b.CivicState.Unsaved) = (0, 0);
            if (b.Kind != BuildingKind.Zoned)
            {
                expense += Specs.UtilityUpkeep(b.Kind, factor);
                b.ServiceState.LoadsToday = 0;
                if (Specs.IsPark(b.Kind)) tickets += CloseParkDay(b);
                if (b.Kind == BuildingKind.NightMarket) income += Budget.LastNightMarket = CloseNight(b);
                continue;
            }
            if (b.Abandoned)
            {
                b.TaxPaid = 0;
                b.Happiness.Value = -1;
                derelicts.Add(b);
                continue;
            }
            var fullDay = false;
            var held = InProtest(b);
            var day = new WorkDay(b.DueToday, b.ArrivalsToday, b.CommuteSumToday, b.CommuteCountToday);
            if (b.Zone == ZoneType.Residential)
            {
                b.CommuteYesterday = day.Commute;
                if (outingsKnown) CivicServices.CloseOutings(b.CivicState, _civic.Coverage.ParkNear(b.Cell), _wentOut[b.Id] + Crowd.WentOutFrom(b.Id), b.Occupants, NeedsServices);
                CloseHappiness(b);
                outPeople += (long)MathF.Round(b.OutShareYesterday * b.Occupants);
                allPeople += b.Occupants;
                Collect(TaxOf(b));
            }
            else
            {
                // people hired after the morning were never due, so they are not absent
                b.CommuteYesterday = day.Commute;
                (staffDue, staffCame) = (staffDue + day.Due, staffCame + Math.Min(day.Arrived, day.Due));
                outsiders += b.MallState.OutsideBy.Sum() - b.MallState.Flown;
                flown += b.MallState.Flown;
                fullDay = b.IsMall && _malls.CloseDay(b.Id);
                b.Attendance = day.Attendance;
                var usual = TaxOf(b);
                var due = b.Zone == ZoneType.Commercial ? (long)(usual * boost) : usual;
                if (!held) trade += due - usual;
                Collect(due);
            }
            // whoever would rather move has had a bad day, and nobody else has
            b.Exit = ExitReasonOf(b, Tuning.ExitAttendance);
            var bad = b.Exit != ExitReason.None;
            DailyGarbage(b);
            // the street in front of it was closed by others: that is not held against it
            if (!held) DerelictClock.CloseDay(b.LandState, bad);
            if (bad && !held) KeepDay(b, b.Exit);
            else if (!held && !(b.IsMall && b.WeakDays > 0)) b.Past.Clear();
            var level = b.Level;
            if (DerelictClock.GivesUp(b.LandState)) Abandon(b);
            else if (fullDay && !held) ReviewMall(b);
            if (!b.Abandoned) CloseGoodDay(b, bad, level);
            Life.Close(b.Id);
            b.DeliveriesToday = 0;
            b.ServedMalls.Clear();

            void Collect(long tax)
            {
                b.TaxPaid = held ? 0 : tax;
                income += b.TaxPaid;
                withheld += tax - b.TaxPaid;
            }
        }

        CollectTrips();

        for (var c = 0; c < Grid.CellCount; c++)
            if (Roads.Lanes[c] > 0 && !IsGate(c) && !Roads.Highway[c] && !Roads.IsRing(c))
                upkeep += Specs.RoadUpkeepPer2Lanes * (Roads.Lanes[c] / 2) * (Water[c] ? BridgeUpkeepFactor : 1);

        upkeep += DeckUpkeep();
        foreach (var i in Roads.Interchanges) upkeep += Specs.InterchangeUpkeep(i.Kind, i.Aloft);
        upkeep += FootbridgeUpkeep * _crossings.Bridges.Count;
        foreach (var r in Roads.Roundabouts) upkeep += Specs.RoundaboutUpkeep(r.Size);

        for (var c = 0; c < Grid.CellCount; c++)
            if (Industry[c] != IndustryKind.None) upkeep += IndustrySpecs.CellUpkeep(Industry[c]);
        expense += (long)Math.Round(upkeep * factor);
        if (HasOwnHighway) expense += OwnHighwayUpkeep;

        HappinessDaily();
        if (outingsKnown) OutShare = allPeople > 0 ? outPeople / (float)allPeople : 1;
        Life.JoblessLeave();
        DerelictsDaily(derelicts);
        PlanShopping();
        PlanOutings();
        EventsDaily(trade);
        Budget.LastFairs = FairDaily();
        Flights.CloseDay();
        Outsiders.PlanDay(_malls.Standing, Clock.Day, SeatsForShoppers);
        income += Budget.LastFairs;
        income += Budget.LastWholesale = WholesaleGoods.CloseDay();

        foreach (var b in Buildings) b?.LastDay.DayBegins(b);
        Trips.DayEnds();
        Jams.DayEnds();
        _garbage.EmptyDumps();
        Traffic.StartDay();
        MetroDaily(ref income, ref expense);
        BusDaily(ref income, ref expense);
        income += tickets;
        Budget.LastTickets = tickets;
        var byRail = Rail.CloseDay();
        Budget.LastExports = (long)(_freight.CloseExports() - byRail) * FirmSpecs.ExportPay;
        Budget.LastRail = (long)byRail * PortSpecs.ExportPay;
        income += Budget.LastExports + Budget.LastRail;
        Budget.LastParking = ParkingFees();
        income += Budget.LastParking;
        Budget.LastOutsideTrade = outsiders * CommerceSpecs.OutsiderPays;
        Budget.LastAirport = flown * CommerceSpecs.OutsiderPays;
        income += Budget.LastOutsideTrade + Budget.LastAirport;
        CrimeLossYesterday = (long)Math.Round(stolen * CivicSpecs.CrimeCost * factor);
        UnsavedLossYesterday = (long)Math.Round(unsaved * CivicSpecs.UnsavedCost * factor);
        expense += CrimeLossYesterday + UnsavedLossYesterday;
        ProtestLossYesterday = withheld;
        if (Budget.Settle(income, expense)) Emit(SimEvent.Bankrupt);
        if (Milestones.Close(new(Budget.LastIncome - Budget.LastExpense, staffDue, staffCame), Clock.Day + 1)) Emit(SimEvent.Milestone);
        CityVersion++;
    }
}
