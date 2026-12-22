namespace OpenCity.Sim;

/// <summary>Midnight: every building settles its day, and the city its books.</summary>
public sealed partial class SimWorld
{
    private void DailyStep()
    {
        long income = 0, expense = 0, tickets = 0;
        var p = People;
        SafetyDaily();
        EmergencyDaily();
        RecomputeCivic();
        IndustryDaily();
        CountIdleLand();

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
            if (b.Zone == ZoneType.Residential)
            {
                if (b.CommuteCountToday > 0)
                {
                    var avg = b.CommuteSumToday / b.CommuteCountToday;
                    var target = Math.Clamp(1.15f - avg / 60f - ServicePenalty(b) - ServiceGap(b) + Specs.EducationLandValue * b.Education, 0.1f, 1f);
                    b.OwnValue = b.OwnValue * 0.5f + target * 0.5f;
                    Revalue(b);
                    b.CommuteYesterday = avg;
                    bad = avg > 75;
                }
                else
                {
                    b.CommuteYesterday = 0;
                    bad = false;
                }
                income += b.TaxPaid = TaxOf(b);
            }
            else
            {
                // people hired after the morning were never due, so they are not absent
                b.CommuteYesterday = b.CommuteCountToday > 0 ? b.CommuteSumToday / b.CommuteCountToday : 0;
                fullDay = b.IsMall && CloseTheTill(b);
                b.Attendance = new WorkDay(b.DueToday, b.ArrivalsToday, b.CommuteSumToday, b.CommuteCountToday).Attendance;
                LandValue.CloseDay(b.LandState, LandValue.EarnedAtWork(b.Attendance, ServicePenalty(b), ServiceGap(b)));
                Revalue(b);
                b.Exit = b.Industry != IndustryKind.None ? ExitReasonOf(b, Budget.Tax(b.Industry)) : ExitReason.None;
                bad = DerelictClock.BadDayAtWork(b.LandState, b.Occupants);
                income += b.TaxPaid = TaxOf(b);
            }
            if (!b.HasUtilities) bad = true;
            DailyGarbage(b);
            DerelictClock.CloseDay(b.LandState, bad);
            if (DerelictClock.GivesUp(b.LandState, b.HasUtilities, Rng)) Abandon(b);
            else if (fullDay) ReviewMall(b);
            b.ArrivalsToday = 0;
            b.DeliveriesToday = 0;
            b.ServedMalls.Clear();
            b.DueToday = 0;
            b.CommuteSumToday = 0;
            b.CommuteCountToday = 0;
        }

        for (var c = 0; c < Grid.CellCount; c++)
            if (Roads.Lanes[c] > 0 && !IsFixedGate(c) && !Roads.Highway[c])
                expense += Specs.RoadUpkeepPer2Lanes * (Roads.Lanes[c] / 2) * (Water[c] ? BridgeUpkeepFactor : 1);

        for (var c = 0; c < Grid.CellCount; c++)
            if (Industry[c] != IndustryKind.None) expense += IndustrySpecs.CellUpkeep(Industry[c]);

        for (var r = 0; r < p.Capacity; r++)
        {
            if (!p.Alive[r] || p.Home[r] < 0) continue;
            if (p.Worker[r] && p.Job[r] == Residents.None && ++p.UnemployedDays[r] >= 5) RemoveResident(r);
        }
        PlanShopping();

        _garbage.EmptyDumps();
        Traffic.StartDay();
        MetroDaily(ref income, ref expense);
        BusDaily(ref income, ref expense);
        income += tickets;
        Budget.LastTickets = tickets;
        if (Budget.Settle(income, expense)) Emit(SimEvent.Bankrupt);
        CityVersion++;
    }
}
