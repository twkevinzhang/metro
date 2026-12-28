using System.Text.Json;

namespace OpenCity.Sim.Tests.City;

/// <summary>More buses in the rush hours, in a whole city.</summary>
public class RushBusTests
{
    private const int Hour = SimClock.TicksPerDay / 24;
    private static readonly int Y = Grid.Size / 2;
    private static readonly Int2[] Stops = [new(30, Y), new(45, Y), new(65, Y), new(77, Y)];

    /// <summary>Homes in the west and factories in the middle of one long street, with a line of buses between them.</summary>
    private static SimWorld Town(int buses, int rush)
    {
        var w = MallTown.Create(homes: 16, factories: 14);
        Assert.True(w.PlaceUtility(new(102, Y + 1), BuildingKind.BusDepot));
        foreach (var s in Stops) Assert.True(w.ToggleBusStop(s));
        Assert.True(w.CreateBusLine(Stops, false));
        Assert.True(w.SetLineBuses(Line(w).Id, buses));
        Assert.True(w.SetLineRushBuses(Line(w).Id, rush));
        return w;
    }

    private static BusLine Line(SimWorld w) => w.Buses.Lines[0];

    private static void RunTo(SimWorld w, int hour)
    {
        do w.Step();
        while (w.Clock.Tick % Hour != 0 || (int)w.Clock.HourOfDay != hour);
    }

    private static SimWorld Reload(SimWorld w)
    {
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        s.Position = 0;
        return SaveGame.Load(s);
    }

    [Fact]
    public void WorkIsChosenByTheRush_ShoppingByTheHour()
    {
        var w = Town(3, 12);
        w.BeginLeap();
        RunTo(w, 3);
        w.EndLeap();
        Assert.False(w.Buses.Rush);
        var (home, firm) = (w.At(30), w.At(65));
        float Ride(bool commute, bool live) => w.Weigh(new SetsOut(0, w.People.Token(0), home.Id, firm.Id, SimWorld.KindCar, commute, CarFree: true, RememberedDrive: 0), w.Traffic.Paths, live).Rides.Bus;
        var (work, shop, now) = (Ride(true, false), Ride(false, false), Ride(true, true));
        List<RideEnd> Reach() => [.. w.AskAboutCommutes().RidesFrom(home.Id)];
        var reach = Reach();
        // what decides where they work: from home, and for those who come in from outside
        CommuteChoice Chosen() => w.AskAboutCommutes().Choose(0, home.Id, firm.Id, carFree: true, jam: 100);
        var chosen = Chosen();
        Assert.Equal(ShopMode.Bus, chosen.By);
        var round = w.BusHeadwayMinutes(Line(w)) * 3 * 60 / (float)SimClock.CalendarPerPhysics;
        // half the time between two buses is the wait: that of twelve for the way to work, of three for all who go now
        Assert.Equal(round / 6 - round / 24, shop - work, 1f);
        Assert.Equal(shop, now);

        // the same as if as many ran all day
        w.SetLineBuses(Line(w).Id, 12);
        Assert.Equal(work, Ride(false, false), 0.5f);
        Assert.Equal(chosen.Minutes, Chosen().Minutes, 0.05f);
        Assert.Equal(reach.Select(e => e.Cell), Reach().Select(e => e.Cell));
        Assert.All(reach.Zip(Reach()), p => Assert.Equal(p.First.Seconds, p.Second.Seconds, 0.5f));
        w.SetLineBuses(Line(w).Id, 3);
        w.SetLineRushBuses(Line(w).Id, 3);
        Assert.Equal(shop, Ride(true, false), 0.5f);
        Assert.True(Chosen().Minutes > chosen.Minutes + 0.5f);
        Assert.Contains(reach.Zip(Reach()), p => p.Second.Seconds > p.First.Seconds + 1);
    }

    [Fact]
    public void BothNumbersOutliveASave()
    {
        var w = Town(3, 12);
        Assert.True(w.PlaceUtility(new(106, Y + 1), BuildingKind.CoachTerminal));
        var terminal = w.Buses.Coaches[0].Terminal;
        w.SetCoaches(terminal, 4);
        w.SetRushCoaches(terminal, 9);
        w.BeginLeap();
        RunTo(w, 8);
        w.EndLeap();
        Assert.Equal(12 + 9, w.BusesOut);
        var copy = Reload(w);
        Assert.Equal((3, 12), (Line(copy).Buses, Line(copy).RushBuses));
        Assert.Equal((4, 9), (copy.CoachesOf(terminal)!.Value.Coaches, copy.CoachesOf(terminal)!.Value.RushCoaches));
        Assert.True(copy.Buses.Rush);
        Assert.Equal(12 + 9, copy.BusesOut);

        // the same numbers twice are saved as they always were, and an old save has but one
        w.SetLineRushBuses(Line(w).Id, 3);
        w.SetRushCoaches(terminal, 4);
        var d = SaveGame.Capture(w);
        Assert.Null(d.BusLines![0].RushBuses);
        Assert.All(d.Buildings, b => Assert.Null(b.RushCoaches));
        Assert.DoesNotContain("Rush", JsonSerializer.Serialize(d));
        copy = Reload(w);
        Assert.Equal((3, 3), (Line(copy).Buses, Line(copy).RushBuses));
        Assert.Equal((4, 4), (copy.CoachesOf(terminal)!.Value.Coaches, copy.CoachesOf(terminal)!.Value.RushCoaches));
        Assert.Equal(3 + 4, copy.BusesOut);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LeapingKeepsTheSameHours(bool leaping)
    {
        var w = Town(3, 12);
        if (leaping) w.BeginLeap();
        RunTo(w, 0);
        foreach (var (hour, buses) in new[] { (5, 3), (8, 12), (12, 3), (17, 12), (22, 3) })
        {
            RunTo(w, hour);
            Assert.Equal((hour, buses), (hour, w.BusesOut));
        }
        RunTo(w, 0);
        Assert.True(Line(w).RidersYesterday > 0);
        Assert.Equal(Line(w).RidersYesterday * BusNetwork.Fare - 600, Line(w).BalanceYesterday);
        // the last to go out for the evening are home by then
        RunTo(w, 3);
        Assert.Equal(0, w.BusTripsInProgress);
    }
}
