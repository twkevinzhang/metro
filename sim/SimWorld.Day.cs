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
                if (Specs.IsPark(b.Kind))
                {
                    if (b.Kind == BuildingKind.AmusementPark) tickets += (long)b.VisitorsToday * Specs.AmusementTicket;
                    b.VisitorsYesterday = b.VisitorsToday;
                    b.VisitorsToday = 0;
                }
                continue;
            }
            if (b.Abandoned)
            {
                b.TaxPaid = 0;
                if (++b.AbandonedDays >= 3) Demolish(b.Id);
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
                b.Attendance = b.DueToday > 0 ? Math.Min(1f, b.ArrivalsToday / (float)b.DueToday) : 1f;
                b.OwnValue = b.OwnValue * 0.5f + Math.Clamp(b.Attendance - ServicePenalty(b) - ServiceGap(b), 0.1f, 1f) * 0.5f;
                Revalue(b);
                b.Exit = b.Industry != IndustryKind.None ? ExitReasonOf(b, Budget.Tax(b.Industry)) : ExitReason.None;
                bad = b.Exit != ExitReason.None || b.Occupants > 0 && b.Attendance < 0.3f;
                income += b.TaxPaid = TaxOf(b);
            }
            if (!b.HasUtilities) bad = true;
            DailyGarbage(b);
            b.BadDays = bad ? b.BadDays + 1 : 0;
            // no water or power, or too much tax: they go at once. Bad traffic drives them out a few at a time,
            // and each one that goes leaves the road a little emptier for the rest.
            var jammed = b.HasUtilities && b.Exit != ExitReason.Tax;
            if (b.BadDays >= IndustrySpecs.ExitDays && (!jammed || Rng.NextDouble() < IndustrySpecs.JamExitChance)) Abandon(b);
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

        foreach (var d in Buildings)
            if (d is { Kind: BuildingKind.GarbageDump }) d.CollectedToday = 0;
        Traffic.StartDay();
        MetroDaily(ref income, ref expense);
        BusDaily(ref income, ref expense);
        income += tickets;
        Budget.LastTickets = tickets;
        if (Budget.Settle(income, expense)) Emit(SimEvent.Bankrupt);
        CityVersion++;
    }

    /// <summary>Land value from what is nearby: the river, parks and metro stations.</summary>
    /// <summary>Small buildings hold fewer, better-off households and shops: each pays more tax.</summary>
    private float DensityTax(Building b) => b.Low ? LowDensityTaxFactor : 1f;
}
