using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class IndustryTests
{
    private const int Day = 1440 * SimClock.TicksPerGameMinute;

    internal static void Ticks(SimWorld w, int n)
    {
        for (var i = 0; i < n; i++) w.Step();
    }

    /// <summary>Highway + a street with power and water at the end.</summary>
    private static SimWorld Town()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.Money = 1_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(60, y), 4);
        w.PlaceUtility(new(58, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(56, y + 1), BuildingKind.WaterPump);
        return w;
    }

    /// <summary><see cref="Town"/> with ten cells of one industry and twenty of housing along the street.</summary>
    internal static SimWorld IndustryTown(IndustryKind kind)
    {
        var w = Town();
        var y = Grid.Size / 2;
        w.PaintIndustry(new(40, y - 1), new(49, y - 1), kind);
        w.PaintZone(new(28, y - 1), new(37, y - 1), ZoneType.Residential);
        w.PaintZone(new(28, y + 1), new(37, y + 1), ZoneType.Residential);
        return w;
    }

    /// <summary>A park that takes whatever the factories of <see cref="IndustryTown"/> make: without one their goods have nowhere to go.</summary>
    private static Building WithPark(SimWorld w)
    {
        var park = MallTown.GrowIndustry(w, new(52, Grid.Size / 2 - 1), IndustryKind.Logistics, 3);
        for (var k = 0; k < park.Capacity; k++) w.NewResident(Residents.Outside, park.Id);
        w.Tuning.LogisticsLorries = [20, 20, 20];
        return park;
    }

    [Fact]
    public void PaintIndustry_ChargesPrepCostPerChangedCell()
    {
        var w = Town(); var y = Grid.Size / 2; var before = w.Budget.Money;
        Assert.True(w.PaintIndustry(new(30, y - 1), new(39, y - 1), IndustryKind.Electronics));
        Assert.Equal(before - 10 * 600, w.Budget.Money);
        Assert.Equal(IndustryKind.Electronics, w.Industry[Grid.Index(30, y - 1)]);
        Assert.Equal(ZoneType.Industrial, w.Zones[Grid.Index(30, y - 1)]);
        Assert.True(w.PaintIndustry(new(30, y - 1), new(39, y - 1), IndustryKind.Electronics));
        Assert.Equal(before - 10 * 600, w.Budget.Money);
    }

    [Fact]
    public void PaintIndustry_NotEnoughMoney_ChangesNothing()
    {
        var w = Town(); var y = Grid.Size / 2; w.Budget.Money = 1_000;
        Assert.False(w.PaintIndustry(new(30, y - 1), new(39, y - 1), IndustryKind.Headquarters));
        Assert.Equal(1_000, w.Budget.Money);
        Assert.Equal(IndustryKind.None, w.Industry[Grid.Index(30, y - 1)]);
    }

    [Fact]
    public void EmptyIndustryLand_CostsUpkeepEveryDay()
    {
        var w = SimWorld.CreateEmpty(1); w.Budget.Money = 1_000_000;
        w.PaintIndustry(new(80, 80), new(89, 89), IndustryKind.Headquarters);
        var after = w.Budget.Money;
        Ticks(w, Day);
        // the day starts at 06:00, so the hours after midnight already pay a share of the next day's books
        Assert.Equal(after - 100 * 15, w.Budget.Money - w.Budget.PaidToday);
    }

    [Fact]
    public void IndustryBuilding_UsesKindCapacity()
    {
        Assert.Equal(400, IndustrySpecs.Capacity(IndustryKind.Headquarters, 3));
        Assert.Equal(6, IndustrySpecs.Capacity(IndustryKind.Logistics, 1));
        var b = new Building { Zone = ZoneType.Industrial, Industry = IndustryKind.Electronics, Level = 2 };
        Assert.Equal(64, b.Capacity);
        Assert.Equal(8, b.UtilityLoad);
    }

    [Fact]
    public void PaintZoneResidential_ClearsIndustry()
    {
        var w = Town(); var y = Grid.Size / 2;
        w.PaintIndustry(new(30, y - 1), new(30, y - 1), IndustryKind.Logistics);
        w.PaintZone(new(30, y - 1), new(30, y - 1), ZoneType.Residential);
        Assert.Equal(IndustryKind.None, w.Industry[Grid.Index(30, y - 1)]);
    }

    private static IndustryBlock Block(SimWorld w, int x, IndustryKind k)
    {
        w.Budget.Money = 1_000_000;
        w.PaintIndustry(new(x, 70), new(x, 70), k);
        return w.IndustryBlockAt(Grid.Index(x, 70));
    }

    [Fact]
    public void Logistics_BlockedFarFromHighway()
    {
        var w = SimWorld.CreateNew(3);
        Assert.Equal(IndustryBlock.None, Block(w, SimWorld.HighwayX + IndustrySpecs.LogisticsHighwayCells, IndustryKind.Logistics));
        Assert.Equal(IndustryBlock.Highway, Block(w, SimWorld.HighwayX + IndustrySpecs.LogisticsHighwayCells + 1, IndustryKind.Logistics));
    }

    [Fact]
    public void Electronics_And_Headquarters_NeedEducation()
    {
        var w = SimWorld.CreateEmpty(1);
        Assert.Equal(IndustryBlock.Education, Block(w, 80, IndustryKind.Electronics));
        Assert.Equal(IndustryBlock.Education, Block(w, 81, IndustryKind.Headquarters));
        Assert.Equal(IndustryBlock.None, Block(w, 82, IndustryKind.Manufacturing));
        Assert.Equal(IndustryBlock.NotIndustry, w.IndustryBlockAt(Grid.Index(90, 70)));
    }

    [Fact]
    public void Headquarters_WantGraduates_ThenValuableLand()
    {
        var w = IndustryTown(IndustryKind.Headquarters);
        Ticks(w, SimWorld.CityStepTicks * 40);
        var cell = Enumerable.Range(0, Grid.CellCount).First(i => w.Industry[i] == IndustryKind.Headquarters && w.BuildingAt[i] < 0);
        Assert.Equal(IndustryBlock.Education, w.IndustryBlockAt(cell));
        w.TeachEveryone(Schooling.University);
        Assert.True(w.Hireable(IndustryKind.Headquarters) >= 30);
        Assert.NotEqual(IndustryBlock.Education, w.IndustryBlockAt(cell));
    }

    [Fact]
    public void BlockedLand_StaysEmpty_OpenLandFills()
    {
        var blocked = IndustryTown(IndustryKind.Electronics);
        Ticks(blocked, SimWorld.CityStepTicks * 60);
        Assert.DoesNotContain(blocked.Buildings, b => b is { Zone: ZoneType.Industrial });
        var open = IndustryTown(IndustryKind.Manufacturing);
        Ticks(open, SimWorld.CityStepTicks * 60);
        Assert.Contains(open.Buildings, b => b is { Industry: IndustryKind.Manufacturing });
    }

    [Fact]
    public void HeadquartersStaff_LeaveBetween830And900()
    {
        var w = IndustryTown(IndustryKind.Headquarters);
        Ticks(w, SimWorld.CityStepTicks * 40); // homes first: the offices want valuable neighbours
        w.TeachEveryone(Schooling.University);
        Ticks(w, SimWorld.CityStepTicks * 60);
        var staff = Enumerable.Range(0, w.People.Capacity)
            .Where(r => w.People.Alive[r] && w.People.Job[r] >= 0 && w.Buildings[w.People.Job[r]]!.Industry == IndustryKind.Headquarters).ToList();
        Assert.NotEmpty(staff);
        Assert.All(staff, r => Assert.InRange(w.People.WorkMinute[r], 510, 540));
    }

    [Fact]
    public void NoSamples_ScoresAreOne()
    {
        var w = SimWorld.CreateEmpty(1);
        Ticks(w, Day);
        foreach (var k in IndustrySpecs.All)
        {
            Assert.Equal(1f, w.CommuteScore(k));
            Assert.Equal(1f, w.FreightScore(k));
            Assert.Equal(1f, w.FreightRatio(k));
        }
    }

    [Fact]
    public void WorkingTown_RecordsCommuteAndFreightForItsKind()
    {
        var w = IndustryTown(IndustryKind.Manufacturing);
        Ticks(w, Day * 4);
        Assert.InRange(w.CommuteMinutes(IndustryKind.Manufacturing), 0.1f, 90f);
        Assert.InRange(w.FreightRatio(IndustryKind.Manufacturing), 0.3f, 4f);
        Assert.NotEqual(1f, w.FreightRatio(IndustryKind.Manufacturing));
        Assert.Equal(0f, w.CommuteMinutes(IndustryKind.Headquarters));
    }

    [Fact]
    public void FreshMap_IndustryDemandIsPositive_WithoutAnyPopulation()
    {
        var w = Town(); Ticks(w, SimWorld.CityStepTicks);
        Assert.Equal(0, w.Population);
        Assert.True(w.IndustryDemand(IndustryKind.Manufacturing) > 0.5f);
    }

    [Fact]
    public void HigherIndustryTax_LowersThatKindOnly()
    {
        var w = Town(); Ticks(w, SimWorld.CityStepTicks);
        var m = w.IndustryDemand(IndustryKind.Manufacturing); var e = w.IndustryDemand(IndustryKind.Electronics);
        w.Budget.SetIndustryTax(IndustryKind.Manufacturing, 13); Ticks(w, SimWorld.CityStepTicks);
        Assert.Equal(m - 0.16f, w.IndustryDemand(IndustryKind.Manufacturing), 2);
        Assert.Equal(e, w.IndustryDemand(IndustryKind.Electronics), 2);
    }

    [Fact]
    public void TaxBeyondWhatAKindBears_StopsItComing()
    {
        var w = Town();
        foreach (var k in IndustrySpecs.All)
        {
            w.Budget.SetIndustryTax(k, IndustrySpecs.TaxTolerance(k)); Ticks(w, SimWorld.CityStepTicks);
            Assert.True(w.IndustryDemand(k) > 0, $"{k} at a rate it accepts");
            w.Budget.SetIndustryTax(k, IndustrySpecs.TaxTolerance(k) + 1); Ticks(w, SimWorld.CityStepTicks);
            Assert.True(w.IndustryDemand(k) <= 0, $"{k} at a rate it leaves for");
        }
    }

    [Fact]
    public void CityDemand_SpeaksForTheKindsThatHaveLand()
    {
        var w = Town(); var y = Grid.Size / 2;
        w.Budget.SetIndustryTax(IndustryKind.Manufacturing, 20); Ticks(w, SimWorld.CityStepTicks);
        Assert.True(w.DemandI > 0); // nothing prepared yet: some kind would come
        w.PaintIndustry(new(40, y - 1), new(49, y - 1), IndustryKind.Manufacturing); Ticks(w, SimWorld.CityStepTicks);
        Assert.Equal(w.IndustryDemand(IndustryKind.Manufacturing), w.DemandI);
        // electronics would come, but not to a town without schools: its land does not count
        w.PaintIndustry(new(50, y - 1), new(52, y - 1), IndustryKind.Electronics); Ticks(w, SimWorld.CityStepTicks);
        Assert.True(w.IndustryDemand(IndustryKind.Electronics) > 0);
        Assert.Equal(w.IndustryDemand(IndustryKind.Manufacturing), w.DemandI);
    }

    [Fact]
    public void PowerThatCannotSupplyAnotherFirm_BringsNoMore()
    {
        var w = SimWorld.CreateNew(3); var y = Grid.Size / 2;
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(150, y), 4);
        w.PlaceUtility(new(58, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(56, y + 1), BuildingKind.WaterPump);
        // three homes leave 397 units: 198 factories of 2 units and one to spare. Factories, because they take anybody:
        // three homes could never school the staff that a hundred electronics firms wait for
        w.PaintZone(new(30, y - 1), new(32, y - 1), ZoneType.Residential);
        while (w.Buildings.Count(b => b is { Zone: ZoneType.Residential, Kind: BuildingKind.Zoned }) < 3) w.Step();
        w.PaintIndustry(new(34, y - 1), new(150, y - 1), IndustryKind.Manufacturing);
        w.PaintIndustry(new(60, y + 1), new(150, y + 1), IndustryKind.Manufacturing);
        Ticks(w, SimWorld.CityStepTicks * 100);
        var firms = w.Buildings.Where(b => b is { Industry: IndustryKind.Manufacturing }).ToList();
        Assert.InRange(firms.Count, 180, 198);
        Assert.All(firms, b => Assert.True(b!.HasUtilities));
    }

    [Fact]
    public void NoIndustry_TownStaysAVillage()
    {
        var w = Town(); var y = Grid.Size / 2;
        w.PaintZone(new(28, y - 1), new(55, y - 1), ZoneType.Residential);
        w.PaintZone(new(28, y + 1), new(50, y + 1), ZoneType.Commercial);
        Ticks(w, Day * 10);
        Assert.InRange(w.Population, 1, 800);
    }

    [Fact]
    public void Industry_PullsInResidents()
    {
        var w = IndustryTown(IndustryKind.Manufacturing);
        Ticks(w, Day * 6);
        Assert.True(w.Jobs >= 50, $"jobs={w.Jobs}");
        Assert.True(w.Population > 100, $"pop={w.Population}");
    }

    [Fact]
    public void CommutersFromOutside_MoveIn_WhenThereAreHomes()
    {
        var w = Town(); var y = Grid.Size / 2;
        w.PaintIndustry(new(40, y - 1), new(54, y - 1), IndustryKind.Manufacturing);
        Ticks(w, Day * 2);
        var outside = w.ExternalWorkers;
        Assert.True(outside > 50, $"ext={outside}");
        Assert.True(w.DemandR > 0.3f, $"R={w.DemandR}"); // people who work here want to live here
        w.PaintZone(new(28, y - 1), new(38, y - 1), ZoneType.Residential);
        w.PaintZone(new(28, y + 1), new(50, y + 1), ZoneType.Residential);
        Ticks(w, Day * 3);
        Assert.True(w.ExternalWorkers < outside / 2, $"ext={w.ExternalWorkers} was {outside}");
        Assert.True(w.Employed > outside / 2, $"emp={w.Employed}");
    }

    [Fact]
    public void TaxAboveTolerance_FirmsLeaveAfterFourDays()
    {
        var w = IndustryTown(IndustryKind.Manufacturing);
        WithPark(w);
        Ticks(w, Day * 3);
        Assert.Contains(w.Buildings, b => b is { Zone: ZoneType.Industrial, Abandoned: false });
        w.Budget.SetIndustryTax(IndustryKind.Manufacturing, 15);
        Ticks(w, Day * 3);
        Assert.DoesNotContain(w.Buildings, b => b is { Zone: ZoneType.Industrial, Abandoned: true });
        Assert.Contains(w.Buildings, b => b is { Zone: ZoneType.Industrial, Exit: ExitReason.Tax, BadDays: 3 });
        Ticks(w, Day * 2);
        Assert.Contains(w.Buildings, b => b is { Zone: ZoneType.Industrial, Abandoned: true, Exit: ExitReason.Tax });
    }

    [Fact]
    public void TaxAtTolerance_NobodyLeavesOverIt()
    {
        var w = IndustryTown(IndustryKind.Manufacturing);
        w.Budget.SetIndustryTax(IndustryKind.Manufacturing, 14);
        Ticks(w, Day * 6);
        Assert.Contains(w.Buildings, b => b is { Zone: ZoneType.Industrial });
        Assert.DoesNotContain(w.Buildings, b => b is { Exit: ExitReason.Tax });
    }

    [Fact]
    public void ExitReason_FollowsTheWorstTroubleFirst()
    {
        var b = new Building { Zone = ZoneType.Industrial, Industry = IndustryKind.Logistics, Powered = true, Watered = true, Occupants = 5, Attendance = 1f };
        Assert.Equal(ExitReason.None, SimWorld.ExitReasonOf(b, tax: 9));
        b.FreightRatio = 4f;
        Assert.Equal(ExitReason.Freight, SimWorld.ExitReasonOf(b, tax: 9));
        b.Attendance = 0.49f;
        Assert.Equal(ExitReason.Attendance, SimWorld.ExitReasonOf(b, tax: 9));
        Assert.Equal(ExitReason.Tax, SimWorld.ExitReasonOf(b, tax: 14));
        b.Powered = false;
        Assert.Equal(ExitReason.Utilities, SimWorld.ExitReasonOf(b, tax: 14));
    }

    [Fact]
    public void StaffHiredAfterTheMorning_AreNotCountedAbsent()
    {
        var w = IndustryTown(IndustryKind.Manufacturing);
        Ticks(w, Day);
        Assert.Contains(w.Buildings, b => b is { Zone: ZoneType.Industrial, Occupants: > 0 });
        Assert.DoesNotContain(w.Buildings, b => b is { Exit: ExitReason.Attendance });
    }

    [Fact]
    public void StaffWhoCannotGetToWork_AreCountedAbsent()
    {
        var w = IndustryTown(IndustryKind.Manufacturing);
        Ticks(w, Day * 2);
        var firm = w.Buildings.First(b => b is { Zone: ZoneType.Industrial, Occupants: > 0 })!;
        for (var r = 0; r < w.People.Capacity; r++)
            if (w.People.Alive[r] && w.People.Job[r] == firm.Id) w.People.State[r] = ResidentState.ToHome; // still stuck on last night's way home
        Ticks(w, Day);
        Assert.True(firm.Attendance < 0.5f, $"att={firm.Attendance}");
    }

    [Fact]
    public void JammedFirms_LeaveAFewAtATime_NotAllInOneNight()
    {
        var w = IndustryTown(IndustryKind.Manufacturing);
        WithPark(w);
        Ticks(w, Day * 2);
        var firms = w.Buildings.Where(b => b is { Zone: ZoneType.Industrial, Occupants: > 0 }).Select(b => b!).ToList();
        Assert.True(firms.Count >= 8, $"firms={firms.Count}");
        var gone = new List<int>();
        for (var d = 0; d < 14; d++)
        {
            for (var r = 0; r < w.People.Capacity; r++)
                if (w.People.Alive[r] && w.People.Job[r] >= 0) w.People.State[r] = ResidentState.ToHome; // nobody gets to work
            Ticks(w, Day);
            gone.Add(firms.Count(b => b.Abandoned));
        }
        Assert.Equal(0, gone[2]);
        Assert.InRange(gone[3], 0, firms.Count / 2);
        Assert.True(gone[^1] > 0);
    }

    [Fact]
    public void Workplace_RemembersHowLongItsStaffTravelled()
    {
        var w = IndustryTown(IndustryKind.Manufacturing);
        Ticks(w, 3 * Day);
        var staffed = w.Buildings.Where(b => b is { Zone: ZoneType.Industrial, Abandoned: false, Occupants: > 0 }).ToList();
        Assert.NotEmpty(staffed);
        Assert.Contains(staffed, b => b!.CommuteYesterday > 0);
    }

    [Fact]
    public void IdleLand_IsReportedAfterFiveDays_AsOneBlock()
    {
        var w = SimWorld.CreateEmpty(1); w.Budget.Money = 1_000_000;
        w.PaintIndustry(new(80, 80), new(82, 82), IndustryKind.Manufacturing);
        w.PaintIndustry(new(100, 80), new(107, 80), IndustryKind.Manufacturing); // eight cells: too small to matter
        Ticks(w, 5 * Day);
        Assert.Empty(w.IdleIndustryBlocks());
        Ticks(w, Day);
        Assert.Equal(new Int2(81, 81), Assert.Single(w.IdleIndustryBlocks()));
        w.PaintZone(new(81, 81), new(81, 81), ZoneType.None);
        Assert.Empty(w.IdleIndustryBlocks());
    }

    [Fact]
    public void KindBlock_NamesWhatKeepsAWholeKindAway()
    {
        var w = SimWorld.CreateEmpty(1); w.Budget.Money = 1_000_000;
        Assert.Equal(IndustryBlock.None, w.KindBlock(IndustryKind.Manufacturing));
        Assert.Equal(IndustryBlock.None, w.KindBlock(IndustryKind.Logistics)); // no land yet, so nothing is wrong with it
        Assert.Equal(IndustryBlock.Education, w.KindBlock(IndustryKind.Electronics));
        w.PaintIndustry(new(80, 80), new(80, 80), IndustryKind.Logistics);
        Assert.Equal(IndustryBlock.Highway, w.KindBlock(IndustryKind.Logistics));
    }

    [Fact]
    public void SixteenGraduates_BringOneElectronicsFirm_NotSeveral()
    {
        var w = IndustryTown(IndustryKind.Electronics);
        Ticks(w, SimWorld.CityStepTicks * 40);
        var workers = Enumerable.Range(0, w.People.Capacity).Where(r => w.People.Alive[r] && w.People.Home[r] >= 0 && w.People.Worker[r]).Take(16).ToList();
        Assert.Equal(16, workers.Count);
        foreach (var r in workers) w.Life.Grant(r, Schooling.HighSchool);
        Ticks(w, SimWorld.CityStepTicks * 60);
        Assert.Equal(1, w.Buildings.Count(b => b is { Industry: IndustryKind.Electronics }));
    }
}
