using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class SafetyTests
{
    private const int Minute = SimClock.TicksPerGameMinute;

    /// <summary>A street with a few powered, watered homes on it: far too small to have crime of its own.</summary>
    private static SimWorld Village(bool police)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(new Int2(50, 80), new Int2(110, 80), 2));
        Assert.True(w.PlaceUtility(new Int2(52, 81), BuildingKind.PowerPlant));
        Assert.True(w.PlaceUtility(new Int2(55, 81), BuildingKind.WaterPump));
        if (police) Assert.True(w.PlaceUtility(new Int2(60, 81), BuildingKind.PoliceStation));
        w.PaintZone(new Int2(64, 79), new Int2(100, 79), ZoneType.Residential);
        w.PaintZone(new Int2(104, 81), new Int2(110, 81), ZoneType.Industrial); // people only come where there is work
        w.Prebuild(60);
        return w;
    }

    private static List<Building> Homes(SimWorld w) =>
        w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Occupants: > 0 }).Select(b => b!).ToList();

    private static int PoliceOnRoad(SimWorld w)
    {
        var views = new List<VehicleView>();
        w.SnapshotVehicles(views);
        return views.Count(v => v.Kind == SimWorld.KindPolice);
    }

    [Fact]
    public void Village_HasNoCrime()
    {
        var w = Village(police: false);
        Assert.NotEmpty(Homes(w));
        Assert.False(w.NeedsServices);
        for (var i = 0; i < 72000; i++) w.Step();
        Assert.All(Homes(w), b => Assert.Equal(0, b.Crime));
        Assert.Equal(0, w.CrimeRate);
        Assert.Equal(0, w.CrimesToday + w.CrimesYesterday);
        Assert.Empty(w.Crimes);
    }

    [Fact]
    public void Town_HasMoreCrime_OutsidePoliceReach()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(600);
        w.RecomputeCivic();
        var homes = Homes(w);
        var covered = homes.Where(b => w.PoliceAt(b.Cell) > 0).ToList();
        var open = homes.Where(b => w.PoliceAt(b.Cell) == 0).ToList();
        Assert.NotEmpty(covered);
        Assert.NotEmpty(open);
        Assert.True(open.Average(b => b.Crime) > covered.Average(b => b.Crime) + 0.05f);
        Assert.Equal(open[0].Crime, w.CrimeAt(open[0].Cell));
        Assert.Equal(0, w.CrimeAt(new Int2(1, 1)));
        Assert.InRange(w.CrimeRate, 0.01f, 0.99f);

        // crimes break out through the day, far more of them where no police reach
        int inReach = 0, outside = 0;
        for (var i = 0; i < 240 * Minute; i++)
        {
            w.Step();
            if (i % (10 * Minute) != 0) continue;
            foreach (var e in w.Crimes)
                if (w.PoliceAt(e.Cell) > 0) inReach++; else outside++;
        }
        Assert.True(w.CrimesToday > 0);
        Assert.True(outside > inReach * 2);
    }

    [Fact]
    public void OpenStation_KeepsPatrolCarsOut_UntilBulldozed()
    {
        var w = Village(police: true);
        var seen = 0;
        for (var i = 0; i < 30 * Minute; i++)
        {
            w.Step();
            seen = Math.Max(seen, PoliceOnRoad(w));
        }
        Assert.Equal(Specs.PatrolCars, w.PatrolCarsOut);
        Assert.InRange(seen, 1, Specs.PatrolCars);
        Assert.True(w.PatrolAt(new Int2(61, 80)) > 0);
        Assert.Equal(0, w.PatrolAt(new Int2(61, 120)));

        Assert.True(w.Bulldoze(new Int2(60, 81), new Int2(61, 82)));
        Assert.Equal(0, w.PatrolCarsOut);
        Assert.Equal(0, PoliceOnRoad(w));
        for (var i = 0; i < 20 * Minute; i++) w.Step();
        Assert.Equal(0, w.PatrolCarsOut);
        // the streets forget the patrols after a while
        for (var i = 0; i < Specs.PatrolFadeMinutes * Minute; i++) w.Step();
        Assert.Equal(0, w.PatrolAt(new Int2(61, 80)));
    }

    [Fact]
    public void Station_WithoutARoad_SendsNoPatrols()
    {
        var w = Village(police: false);
        Int2 lane = new(70, 89), end = new(71, 89);
        Assert.True(w.PlaceRoad(lane, end, 2));
        Assert.True(w.PlaceUtility(new Int2(70, 90), BuildingKind.PoliceStation));
        w.Bulldoze(lane, end);
        Assert.Equal(-1, w.BuildingOn(new Int2(70, 90))!.AccessCell);
        for (var i = 0; i < 20 * Minute; i++) w.Step();
        Assert.Equal(0, w.PatrolCarsOut);
    }

    [Fact]
    public void Crime_NearAPatrol_EndsCaught_OthersGetAway()
    {
        var w = Village(police: true);
        for (var i = 0; i < 10 * Minute; i++) w.Step();
        var home = Homes(w).First(b => b.Cell.X < 60 + Specs.ServiceRadius);
        Assert.True(w.StartCrime(home.Cell, 1));
        Assert.False(w.StartCrime(home.Cell, 0));
        var e = Assert.Single(w.Crimes);
        Assert.Equal(home.Cell, e.Cell);
        Assert.Equal(1, e.Kind);
        var ticks = 0;
        for (; ticks < Specs.CrimeMinutes * Minute && w.Crimes.Count > 0; ticks++) w.Step();
        Assert.Empty(w.Crimes);
        Assert.True(ticks < Specs.CrimeMinutes * Minute - Minute);
        Assert.Equal(1, w.CrimesToday);
        Assert.Equal(1, w.CaughtToday);
        Assert.True(home.CrimeHeat < 0);

        var quiet = Village(police: false);
        var victim = Homes(quiet)[0];
        Assert.True(quiet.StartCrime(victim.Cell, 2));
        for (var i = 0; i < Specs.CrimeMinutes * Minute - Minute; i++) quiet.Step();
        Assert.Single(quiet.Crimes);
        for (var i = 0; i < 2 * Minute; i++) quiet.Step();
        Assert.Empty(quiet.Crimes);
        Assert.Equal(0, quiet.CaughtToday);
        Assert.True(victim.CrimeHeat > 0);
    }

    /// <summary>Two cities alike to the last building, one of them with thieves about.</summary>
    [Fact]
    public void Thefts_ComeOffTheTaxOfThatMonthOnly()
    {
        SimWorld robbed = DemoCity.Create(42, warmupDays: 1), plain = DemoCity.Create(42, warmupDays: 1);
        var firm = robbed.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Industry: not IndustryKind.None, Occupants: > 0 }).MaxBy(b => b!.Occupants)!;
        foreach (var w in new[] { robbed, plain })
            foreach (var b in w.Buildings)
                if (b is { Kind: BuildingKind.Zoned }) (b.CivicState.Thefts, b.ArrivalsToday) = (0, b.Occupants);
        firm.CivicState.Thefts = 5;
        void Night(SimWorld w)
        {
            w.Clock.Tick = (w.Clock.Day + 1L) * SimClock.TicksPerDay - 1;
            w.Step();
        }
        Night(robbed);
        Night(plain);
        var due = plain.Buildings[firm.Id]!.TaxPaid;
        Assert.True(due > 10);
        Assert.Equal(due * 0.7, firm.TaxPaid, 1.0);
        Assert.Equal(due - firm.TaxPaid, robbed.TheftLossYesterday - plain.TheftLossYesterday);
        Assert.Equal(0, firm.CivicState.Thefts);
    }

    [Fact]
    public void ServicesAreCalledFor_UntilOneIsNear_AndThieveryIsSaved()
    {
        var w = DemoCity.Create(42);
        w.Prebuild(40);
        Assert.True(w.Population >= CivicSpecs.ServicesFromPopulation);
        BuildingKind[] kinds = [BuildingKind.PoliceStation, BuildingKind.FireStation, BuildingKind.Clinic, BuildingKind.ElementarySchool];
        var before = kinds.Select(w.LeftOut).ToArray();
        foreach (var b in w.Buildings.Where(b => b is not null && kinds.Contains(b.Kind)).ToArray()) w.Bulldoze(b!.Cell, b.Cell);
        Assert.All(before, share => Assert.InRange(share, 0f, 0.99f));
        Assert.All(kinds, k => Assert.Equal(1f, w.LeftOut(k)));
        // without a clinic people fall ill
        Assert.All(w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential }), b => Assert.InRange(b!.StaffState.SickShare, 0.05f, 0.1f));

        var shop = w.Buildings.First(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Commercial })!;
        shop.CivicState.Thefts = 2;
        w.TheftLossYesterday = 123;
        var again = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal((2, 123L), (again.Buildings[shop.Id]!.CivicState.Thefts, again.TheftLossYesterday));
        Assert.Equal(0f, SimWorld.CreateEmpty(1).LeftOut(BuildingKind.Clinic));
    }

    /// <summary>Two cities alike to the last building; in one of them nobody came for the sick of a firm.</summary>
    [Fact]
    public void PeopleNobodySaved_ComeOffTheTaxOfThatDayOnly_AndAreSaved()
    {
        SimWorld sad = DemoCity.Create(42, warmupDays: 1), plain = DemoCity.Create(42, warmupDays: 1);
        var firm = sad.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Industry: not IndustryKind.None, Occupants: > 0 }).MaxBy(b => b!.Occupants)!;
        foreach (var w in new[] { sad, plain })
            foreach (var b in w.Buildings)
                if (b is { Kind: BuildingKind.Zoned }) (b.CivicState.Thefts, b.CivicState.Unsaved, b.ArrivalsToday) = (0, 0, b.Occupants);
        firm.CivicState.Unsaved = 2;
        Assert.Equal(2, SimWorld.Restore(SaveGame.Capture(sad)).Buildings[firm.Id]!.CivicState.Unsaved);
        foreach (var w in new[] { sad, plain })
        {
            w.Clock.Tick = (w.Clock.Day + 1L) * SimClock.TicksPerDay - 1;
            w.Step();
        }
        var due = plain.Buildings[firm.Id]!.TaxPaid;
        Assert.True(due > 10);
        Assert.Equal(due * 0.8, firm.TaxPaid, 1.0);
        Assert.Equal(due - firm.TaxPaid, sad.UnsavedLossYesterday - plain.UnsavedLossYesterday);
        Assert.Equal(0, firm.CivicState.Unsaved);
    }

    /// <summary>What counts is how many of the staff are from off the map. Without police: where they do more than enough, part of it would not show.</summary>
    [Fact]
    public void StaffFromOutside_RaiseCrimeAndFireRisk_AlsoOnceLoadedAgain()
    {
        var w = DemoCity.Create(42);
        w.Prebuild(40);
        Assert.True(w.NeedsServices);
        foreach (var b in w.Buildings.Where(b => b is { Kind: BuildingKind.PoliceStation or BuildingKind.FireStation }).ToArray()) w.Bulldoze(b!.Cell, b.Cell);
        var firm = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Industrial, Abandoned: false }).MaxBy(b => w.StaffOf(b!).Local)!;
        w.RecomputeCivic();
        var (before, crime, fire) = (w.OutsidersAt(firm), firm.Crime, firm.FireRisk);
        for (var i = 0; i < 100; i++) w.NewResident(Residents.Outside, firm.Id);
        w.RecomputeCivic();
        Assert.Equal(before + 100, w.OutsidersAt(firm));
        Assert.InRange(firm.Crime, Math.Min(1, crime + 0.09f), crime + 0.12f);
        Assert.InRange(firm.FireRisk, Math.Min(1, fire + 0.045f), fire + 0.055f);
        // the same once it is loaded again
        var again = SimWorld.Restore(SaveGame.Capture(w)).Buildings[firm.Id]!;
        Assert.Equal((firm.Crime, firm.FireRisk), (again.Crime, again.FireRisk));
    }
}
