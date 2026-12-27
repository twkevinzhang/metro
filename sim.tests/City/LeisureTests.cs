using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class LeisureTests
{
    [Fact]
    public void NewParkKinds_TakeTheirLots_AndLiftLandValue()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(new Int2(30, 80), new Int2(130, 80), 2));
        (BuildingKind kind, int x, int size, float bonus)[] parks =
        [
            (BuildingKind.Playground, 40, 1, Specs.PlaygroundBonus),
            (BuildingKind.SportsPark, 70, 2, Specs.SportsParkBonus),
            (BuildingKind.AmusementPark, 100, 3, Specs.AmusementParkBonus),
        ];
        foreach (var (kind, x, size, bonus) in parks)
        {
            Assert.True(Specs.IsPark(kind));
            var before = w.Budget.Money;
            Assert.Equal(0, w.ParkBonusAt(new Int2(x + size, 81)));
            Assert.True(w.PlaceUtility(new Int2(x, 81), kind));
            w.LightUp();
            Assert.Equal(Specs.UtilityCost(kind), before - w.Budget.Money);
            var b = w.BuildingOn(new Int2(x + size - 1, 81 + size - 1))!;
            Assert.Equal(kind, b.Kind);
            Assert.Equal(size, b.Size);
            Assert.InRange(w.ParkBonusAt(new Int2(x + size, 81)), bonus * 0.7f, bonus);
            Assert.InRange(w.ParkBonusAt(new Int2(x + size - 1 + Specs.ParkRadius(kind), 81)), 0.01f, bonus * 0.7f);
            Assert.Equal(0, w.ParkBonusAt(new Int2(x + size + Specs.ParkRadius(kind) + 2, 81)));
        }
        Assert.True(Specs.IsPark(BuildingKind.SmallPark) && Specs.IsPark(BuildingKind.LargePark));
        Assert.False(Specs.IsPark(BuildingKind.Clinic));
        Assert.Equal(Specs.LargeParkRadius, Specs.ParkRadius(BuildingKind.LargePark));
        Assert.Equal(0, Specs.ParkRadius(BuildingKind.Zoned));
    }

    [Fact]
    public void AmusementPark_DrawsVisitorsByCar_AndSellsTickets()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(600);
        Building Park(BuildingKind k) => Assert.Single(w.Buildings, b => b is not null && b.Kind == k)!;
        var fun = Park(BuildingKind.AmusementPark);
        var sports = Park(BuildingKind.SportsPark);
        var play = Park(BuildingKind.Playground);
        Assert.True(fun.AccessCell >= 0 && sports.AccessCell >= 0);

        var carsSeen = 0;
        var drawn = false;
        var views = new List<VehicleView>();
        // 06:00 to just past midnight
        for (var i = 0; i < 18 * 3000 + 50; i++)
        {
            w.Step();
            carsSeen = Math.Max(carsSeen, w.VisitorCarsOut);
            if (i % 500 == 0 && !drawn && w.VisitorCarsOut > 0)
            {
                w.SnapshotVehicles(views);
                drawn = views.Exists(v => v.Kind == SimWorld.KindVisitor);
            }
            // 19:00: the day's visitors so far are already counted at the gate
            if (i == 13 * 3000) Assert.True(fun.VisitorsToday > 0);
        }
        Assert.True(drawn);
        Assert.InRange(carsSeen, 1, 60);
        Assert.InRange(fun.VisitorsYesterday, 60, 2_000);
        Assert.InRange(sports.VisitorsYesterday, 30, 2_000);
        Assert.True(play.VisitorsYesterday > 0);
        Assert.Equal(0, fun.VisitorsToday);
        Assert.Equal((long)fun.VisitorsYesterday * Specs.AmusementTicket, w.Budget.LastTickets);
        Assert.True(w.Budget.LastIncome > w.Budget.LastTickets);
        // nobody sets out at night, and those who came have driven home
        Assert.Equal(0, w.VisitorCarsOut);
    }

    [Fact]
    public void SaveLoad_KeepsParks_CrimeAndPatrols()
    {
        var w = DemoCity.Create(5);
        w.Prebuild(400);
        for (var i = 0; i < 2000; i++) w.Step();
        Assert.Equal(Specs.PatrolCars, w.PatrolCarsOut);
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var l = SaveGame.Load(ms);
        foreach (var kind in new[] { BuildingKind.Playground, BuildingKind.SportsPark, BuildingKind.AmusementPark })
        {
            var a = Assert.Single(w.Buildings, b => b is not null && b.Kind == kind)!;
            var b = Assert.Single(l.Buildings, b => b is not null && b.Kind == kind)!;
            Assert.Equal((a.Cell, a.Size), (b.Cell, b.Size));
            Assert.True(l.ParkBonusAt(b.Cell) > 0);
        }
        Assert.InRange(l.CrimeRate, 0.01f, 1f);
        for (var i = 0; i < 2000; i++) l.Step();
        Assert.Equal(Specs.PatrolCars, l.PatrolCarsOut);
    }

    // ---- outings (design section 28) ----

    private static int Y => MallTown.Y;
    private const int Saturday = 5;

    private static Building Put(SimWorld w, BuildingKind kind, int x)
    {
        Assert.True(w.PlaceUtility(new Int2(x, Y + 1), kind));
        return w.BuildingOn(new Int2(x, Y + 1))!;
    }

    private static IEnumerable<Building> Homes(SimWorld w) => w.Buildings.Where(b => b is { Zone: ZoneType.Residential, Abandoned: false, Occupants: > 0 })!;

    [Fact]
    public void Saturday_PeopleTravelToTheAmusementPark_AndPayAtTheGate()
    {
        var w = MallTown.Create(homes: 16, factories: 8);
        var fun = Put(w, BuildingKind.AmusementPark, 104); // far beyond a walk from the homes
        w.RunTo(3, 0);
        var wednesday = fun.VisitorsYesterday;
        Assert.All(Homes(w), h => Assert.Equal(0f, h.OutShareYesterday));

        var most = 0;
        while (w.Clock.Day < Saturday + 1)
        {
            w.Step();
            if (w.Clock.Day != Saturday) continue;
            most = Math.Max(most, fun.VisitorsNow);
            Assert.InRange(fun.VisitorsNow, 0, Specs.ParkCapacity(BuildingKind.AmusementPark));
        }
        Assert.True(most > 0, "somebody was inside at some point");
        Assert.True(fun.VisitorsYesterday > wednesday, $"{fun.VisitorsYesterday} on Saturday, {wednesday} on Wednesday");
        Assert.Equal((long)fun.VisitorsYesterday * Specs.AmusementTicket, w.Budget.LastTickets);
        Assert.Contains(Homes(w), h => h.OutShareYesterday > 0);
        Assert.InRange(w.OutShare, 0.05f, 0.6f);
        w.RunTo(Saturday + 1, 3);
        Assert.Equal(0, fun.VisitorsNow); // everybody has gone home
    }

    [Fact]
    public void AFullPark_TurnsPeopleAway()
    {
        var w = MallTown.Create(homes: 32, factories: 8);
        var park = Put(w, BuildingKind.SmallPark, 104);
        var most = 0;
        while (w.Clock.Day < Saturday + 1)
        {
            w.Step();
            most = Math.Max(most, park.VisitorsNow);
        }
        Assert.Equal(Specs.ParkCapacity(BuildingKind.SmallPark), most);
        Assert.True(park.TurnedAwayYesterday > 0);
    }

    [Fact]
    public void HomesBesideAPark_AreOutEveryDay_AndAVillageDoesNotMissItsOutings()
    {
        var w = MallTown.Create(homes: 16, factories: 8);
        Put(w, BuildingKind.Playground, 26); // homes stand from x = 28 to 35; a playground reaches 4 cells
        w.RunTo(5, 1);
        var near = w.BuildingOn(new Int2(28, Y - 1))!;
        var far = w.BuildingOn(new Int2(35, Y - 1))!;
        Assert.Equal((1f, 1f), (near.OutShareYesterday, near.Leisure));
        Assert.False(w.NeedsServices);
        Assert.Equal((0f, 1f), (far.OutShareYesterday, far.Leisure));
    }

    [Fact]
    public void InATown_HomesThatNeverGetOut_LoseLeisureAndHealth()
    {
        var w = MallTown.Create(homes: 68);
        Put(w, BuildingKind.Playground, 26);
        Assert.True(w.NeedsServices, $"population {w.Population}");
        w.RunTo(4, 1);
        Assert.True(w.NeedsServices, $"population {w.Population}");
        // whichever homes are still lived in: the playground at x = 26 reaches 4 cells
        var near = Homes(w).First(h => h.Cell.X <= 29);
        var far = Homes(w).First(h => h.Cell.X >= 36);
        Assert.Equal(1f, near.Leisure);
        Assert.Equal(0f, far.OutShareYesterday);
        Assert.InRange(far.Leisure, 0.38f, 0.42f); // four midnights: 0.8^4
        w.RecomputeCivic();
        Assert.InRange(near.Health - far.Health, 0.1f, 0.4f); // staying in costs about 0.12 by now; the playground and the factories account for the rest
    }

    [Fact]
    public void ParkDemolishedWhilePeopleAreOnTheirWay_SendsThemHome()
    {
        var w = MallTown.Create(homes: 16, factories: 8);
        var fun = Put(w, BuildingKind.AmusementPark, 104);
        var id = fun.Id;
        w.RunTo(Saturday, 10);
        Assert.True(w.RunUntil(() => fun.VisitorsNow > 0, MallTown.Day / 2));
        Assert.True(w.Bulldoze(new Int2(104, Y + 1), new Int2(104, Y + 1)));
        Assert.Null(w.Buildings[id]);
        var again = Put(w, BuildingKind.SmallPark, 104);
        w.RunTo(Saturday + 1, 3);
        Assert.Equal(0, again.VisitorsNow);
        Assert.DoesNotContain(Enumerable.Range(0, w.People.Capacity), r => w.People.Alive[r] && w.People.State[r] is ResidentState.ToPark or ResidentState.Park or ResidentState.FromPark);
    }

    [Fact]
    public void SaveLoad_KeepsLeisure_AndOldSavesLoadWithAll()
    {
        var w = MallTown.Create(homes: 8, factories: 8);
        var home = Homes(w).First();
        home.CivicState.Leisure = 0.4f;
        using var saved = new MemoryStream();
        SaveGame.Save(w, saved);
        var json = System.Text.Encoding.UTF8.GetString(saved.ToArray());
        var back = SaveGame.Load(new MemoryStream(saved.ToArray()));
        Assert.Equal(home.Leisure, back.Buildings[home.Id]!.Leisure);

        var old = System.Text.RegularExpressions.Regex.Replace(json, ",\"Leisure\":[^,}]+", "");
        Assert.DoesNotContain("Leisure", old);
        Assert.Equal(1f, SaveGame.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(old))).Buildings[home.Id]!.Leisure);
    }

    /// <summary>Who got out before a save is not kept, so the day it was made in says nothing about anybody.</summary>
    [Fact]
    public void TheFirstMidnightAfterALoad_LeavesLeisureAlone()
    {
        var w = MallTown.Create(homes: 8, factories: 8);
        Put(w, BuildingKind.Playground, 26);
        var id = Homes(w).First(h => h.Cell.X <= 29).Id;
        w.Buildings[id]!.CivicState.Leisure = 0.5f;
        using var saved = new MemoryStream();
        SaveGame.Save(w, saved);
        var back = SaveGame.Load(new MemoryStream(saved.ToArray()));
        back.RunTo(1, 1);
        Assert.Equal(0.5f, back.Buildings[id]!.Leisure);
        Assert.Equal(1f, back.OutShare);
        back.RunTo(2, 1);
        Assert.Equal(0.6f, back.Buildings[id]!.Leisure, 5); // a whole day beside the playground
    }
}
