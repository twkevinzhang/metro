namespace OpenCity.Sim;

/// <summary>Midnight: every building settles its day, and the city its books.</summary>
public sealed partial class SimWorld
{
    private void DailyStep()
    {
        long income = 0, expense = 0, tickets = 0, stolen = 0;
        SafetyDaily();
        EmergencyDaily();
        // those who finish a stage tonight count as schooled from tonight
        Life.SchoolDay(Clock.Day, SchoolsNow);
        RecomputeCivic();
        IndustryDaily();
        CountIdleLand();
        Life.CountOutings(ref _wentOut);
        var outingsKnown = !_outingsUnknown;
        _outingsUnknown = false;
        long outPeople = 0, allPeople = 0;

        for (var bi = 0; bi < Buildings.Count; bi++)
        {
            var b = Buildings[bi];
            if (b is null) continue;
            if (b.Kind != BuildingKind.Zoned)
            {
                expense += Specs.UtilityUpkeep(b.Kind);
                if (Specs.IsPark(b.Kind)) tickets += CloseParkDay(b);
                continue;
            }
            if (b.Abandoned)
            {
                b.TaxPaid = 0;
                if (DerelictClock.Decay(b.LandState)) Demolish(b.Id);
                continue;
            }
            bool bad, fullDay = false;
            var day = new WorkDay(b.DueToday, b.ArrivalsToday, b.CommuteSumToday, b.CommuteCountToday);
            if (b.Zone == ZoneType.Residential)
            {
                var home = HomeValue.CloseDay(day, ServicePenalty(b), ServiceGap(b), b.Education);
                if (home.Earned is { } earned)
                {
                    LandValue.CloseDay(b.LandState, earned);
                    Revalue(b);
                }
                b.CommuteYesterday = home.Commute;
                bad = home.Bad;
                if (outingsKnown) CivicServices.CloseOutings(b.CivicState, _civic.Coverage.ParkNear(b.Cell), _wentOut[b.Id], b.Occupants, NeedsServices);
                outPeople += (long)MathF.Round(b.OutShareYesterday * b.Occupants);
                allPeople += b.Occupants;
                income += b.TaxPaid = TaxOf(b);
            }
            else
            {
                // people hired after the morning were never due, so they are not absent
                b.CommuteYesterday = b.CommuteCountToday > 0 ? b.CommuteSumToday / b.CommuteCountToday : 0;
                fullDay = b.IsMall && _malls.CloseDay(b.Id);
                b.Attendance = day.Attendance;
                LandValue.CloseDay(b.LandState, LandValue.EarnedAtWork(b.Attendance, ServicePenalty(b), ServiceGap(b)));
                Revalue(b);
                b.Exit = b.Industry != IndustryKind.None ? ExitReasonOf(b, Budget.Tax(b.Industry)) : ExitReason.None;
                bad = DerelictClock.BadDayAtWork(b.LandState, b.Occupants);
                var due = TaxOf(b);
                var lost = (long)(due * CivicServices.TheftLoss(b.CivicState));
                b.CivicState.Thefts = 0;
                stolen += lost;
                income += b.TaxPaid = due - lost;
            }
            if (!b.HasUtilities) bad = true;
            DailyGarbage(b);
            DerelictClock.CloseDay(b.LandState, bad);
            var level = b.Level;
            if (DerelictClock.GivesUp(b.LandState, b.HasUtilities, Rng)) Abandon(b);
            else if (fullDay) ReviewMall(b);
            else if (b.Zone == ZoneType.Residential && HomeTax.Shrinks(b.Level, Budget.TaxR, Rng))
            {
                b.Level--;
                Life.MoveOut(b.Id, keep: b.Capacity);
            }
            if (!b.Abandoned) CloseGoodDay(b, bad, level);
            Life.Close(b.Id);
            b.DeliveriesToday = 0;
            b.ServedMalls.Clear();
        }

        for (var c = 0; c < Grid.CellCount; c++)
            if (Roads.Lanes[c] > 0 && !IsFixedGate(c) && !Roads.Highway[c])
                expense += Specs.RoadUpkeepPer2Lanes * (Roads.Lanes[c] / 2) * (Water[c] ? BridgeUpkeepFactor : 1);

        expense += DeckUpkeep();
        foreach (var i in Roads.Interchanges) expense += Specs.InterchangeUpkeep(i.Kind);

        for (var c = 0; c < Grid.CellCount; c++)
            if (Industry[c] != IndustryKind.None) expense += IndustrySpecs.CellUpkeep(Industry[c]);

        if (outingsKnown) OutShare = allPeople > 0 ? outPeople / (float)allPeople : 1;
        Life.JoblessLeave();
        PlanShopping();
        PlanOutings();

        _garbage.EmptyDumps();
        Traffic.StartDay();
        MetroDaily(ref income, ref expense);
        BusDaily(ref income, ref expense);
        income += tickets;
        Budget.LastTickets = tickets;
        TheftLossYesterday = stolen;
        if (Budget.Settle(income, expense)) Emit(SimEvent.Bankrupt);
        CityVersion++;
    }
}
