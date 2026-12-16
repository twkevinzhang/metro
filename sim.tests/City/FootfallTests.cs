using System.Text.Json;

namespace OpenCity.Sim.Tests.City;

/// <summary>How long people take to the shops, and how many a place can count on.</summary>
public class FootfallTests
{
    private const int Day = SimClock.TicksPerDay;
    private static readonly int Y = Grid.Size / 2;

    private static void Run(SimWorld w, int ticks)
    {
        for (var i = 0; i < ticks; i++) w.Step();
    }

    /// <summary>One long street with homes around station A and shops around station B, fifty cells apart.</summary>
    private static SimWorld LongStreet(bool metro, int shops = 84)
    {
        Int2 A = new(34, Y - 1), B = new(shops, Y - 1);
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(95, Y), 2);
        w.PlaceUtility(new(50, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(53, Y + 1), BuildingKind.WaterPump);
        w.PlaceUtility(new(56, Y + 1), BuildingKind.SewagePlant);
        Assert.True(w.PlaceStation(A));
        Assert.True(w.PlaceStation(B));
        if (metro) Assert.True(w.CreateMetroLine([A, B], false));
        return w;
    }

    private static int RoadBlock(int x) => SimWorld.BlockOf(Grid.Index(x, Y));

    [Fact]
    public void ShopMinutes_StationBeatsRoad_ForLongTrips()
    {
        var w = LongStreet(metro: true);
        Run(w, Day);
        int home = RoadBlock(34), shop = RoadBlock(84);
        var ride = w.ShopMinutes(home, shop, carFree: false);
        w.DeleteMetroLine(w.Metro.Lines[0].Id);
        Run(w, Day);
        var drive = w.ShopMinutes(home, shop, carFree: false);
        Assert.True(float.IsFinite(drive));
        Assert.True(ride < drive, $"ride={ride} drive={drive}");
    }

    [Fact]
    public void ShopMinutes_ANewLineCountsTheSameDay()
    {
        var w = LongStreet(metro: false);
        Run(w, SimWorld.CityStepTicks);
        var before = w.ShopMinutes(RoadBlock(34), RoadBlock(84), carFree: true);
        Assert.True(w.CreateMetroLine([new(34, Y - 1), new(84, Y - 1)], false));
        Run(w, SimWorld.CityStepTicks * 20);
        Assert.True(w.ShopMinutes(RoadBlock(34), RoadBlock(84), carFree: true) < before);
    }

    [Fact]
    public void ShopMinutes_UnreachableIsInfinite()
    {
        var w = LongStreet(metro: false);
        w.PlaceRoad(new(40, Y + 30), new(60, Y + 30), 2);
        Run(w, SimWorld.CityStepTicks);
        Assert.Equal(float.PositiveInfinity, w.ShopMinutes(RoadBlock(34), SimWorld.BlockOf(Grid.Index(50, Y + 30)), carFree: false));
        Assert.Equal(float.PositiveInfinity, w.ShopMinutes(RoadBlock(34), 0, carFree: false));
    }

    /// <summary>On a short trip the two kinds of people differ: drivers drive, the rest wait for the train.</summary>
    [Theory]
    [InlineData(true, ShopMode.Metro)]
    [InlineData(false, ShopMode.Car)]
    public void ChooseTrip_MatchesWhatStartTripDoes(bool carFree, ShopMode expected)
    {
        var w = LongStreet(metro: true, shops: 48);
        w.PaintZone(new(30, Y + 1), new(38, Y + 1), ZoneType.Residential);
        w.PaintIndustry(new(43, Y + 1), new(49, Y + 1), IndustryKind.Manufacturing);
        Run(w, Day * 2);
        var p = w.People;
        // six in the morning: everybody with a job is at home, about to choose
        var r = Enumerable.Range(0, p.Capacity).First(i => p.Alive[i] && p.Home[i] >= 0 && p.Job[i] >= 0 && Residents.CarFree(i) == carFree && p.State[i] == ResidentState.Home);
        int from = w.Buildings[p.Home[r]]!.AccessCell, to = w.Buildings[p.Job[r]]!.AccessCell;
        while (w.Clock.MinuteOfDay != p.WorkMinute[r] - 1) w.Step();
        while (w.Clock.Tick % SimClock.TicksPerGameMinute != SimClock.TicksPerGameMinute - 1) w.Step();
        var drive = Math.Max(w.Traffic.Paths.TravelSeconds(from, to), p.LastDrive[r] * 60 / (float)SimClock.CalendarPerPhysics);
        var choice = w.ChooseTrip(from, to, from, to, carFree, drive, MetroNetwork.ParkingSeconds);
        Assert.Equal(expected, choice.Mode);
        w.Step();
        Assert.Equal(ResidentState.ToWork, p.State[r]);
        Assert.Equal(choice.Mode == ShopMode.Car, p.Drives[r]);
    }

    [Fact]
    public void QueriesDoNotChangeTheCity()
    {
        SimWorld left = DemoCity.Create(5), watched = DemoCity.Create(5);
        for (var t = 0; t < Day; t++)
        {
            left.Step();
            watched.Step();
            if (t % 100 == 0) Ask(watched);
        }
        Assert.Equal(JsonSerializer.Serialize(SaveGame.Capture(left)), JsonSerializer.Serialize(SaveGame.Capture(watched)));
    }

    /// <summary>Everything the panels and maps read.</summary>
    private static void Ask(SimWorld w)
    {
        for (var block = 0; block < 1024; block += 37) w.ShopMinutes(block, RoadBlock(40), carFree: false);
    }
}
