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
}
