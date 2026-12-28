using System.Text.Json.Nodes;
using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class LastDayTests
{
    private const int Hour = 60 * SimClock.TicksPerGameMinute;

    private static byte[] Saved(SimWorld w)
    {
        using var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        return ms.ToArray();
    }

    private static Building Factory() => new() { Zone = ZoneType.Industrial, Industry = IndustryKind.Manufacturing, Level = 1, FreightMean = 20 };

    [Fact]
    public void AJam_ShowsOnTheHour_AndIsForgottenADayLater()
    {
        var b = Factory();
        Assert.Null(b.LastDay.FreightRatio);
        Assert.Null(b.LastDay.Attendance);
        (b.FreightTripsToday, b.FreightActualToday) = (1, 100);
        b.LastDay.Read(b, 9);
        Assert.Equal(5f, b.LastDay.FreightRatio!.Value, 3);
        // the street is cleared: the next one gets through
        (b.FreightTripsToday, b.FreightActualToday) = (2, 120);
        b.LastDay.Read(b, 10);
        Assert.Equal(3f, b.LastDay.FreightRatio!.Value, 3);
        for (var h = 11; h < 24; h++) b.LastDay.Read(b, h, h == 23);
        (b.FreightTripsToday, b.FreightActualToday) = (0, 0);
        b.LastDay.DayBegins(b);
        for (var h = 0; h < 9; h++) b.LastDay.Read(b, h);
        Assert.Equal(3f, b.LastDay.FreightRatio!.Value, 3);
        b.LastDay.Read(b, 9);
        Assert.Equal(1f, b.LastDay.FreightRatio!.Value, 3);
    }

    [Theory]
    [InlineData(40, 60, 0, false)] // lorries in a jam
    [InlineData(20, 60, 60, true)] // nobody took a load
    [InlineData(22, 60, 15, true)] // taken since a warehouse opened, on roads that were clear all along
    [InlineData(55, 60, 6, false)] // hardly ever stuck in the yard, but long on the road
    [InlineData(20, 60, 0, false)] // nothing wrong
    public void ItKnowsWhetherTheGoodsHadNowhereToGo_OrTheRoadsWereFull(int took, int steps, int stranded, bool unshipped)
    {
        var b = Factory();
        (b.FreightTripsToday, b.FreightActualToday, b.FirmState.FreightSteps, b.FirmState.StrandedSteps) = (1, took, steps, stranded);
        b.LastDay.Read(b, 9);
        Assert.Equal(unshipped, b.LastDay.Unshipped);
    }

    [Fact]
    public void WhoeverIsStillOnTheWay_IsNotAbsentUntilTheDayIsOver()
    {
        var b = Factory();
        (b.DueToday, b.ArrivalsToday, b.CommuteCountToday, b.CommuteSumToday) = (10, 6, 6, 60);
        b.LastDay.Read(b, 8);
        Assert.Equal(1f, b.LastDay.Attendance);
        Assert.Equal(10f, b.LastDay.Commute, 3);
        b.LastDay.Read(b, 23, dayEnds: true);
        Assert.Equal(0.6f, b.LastDay.Attendance!.Value, 3);
    }

    [Fact]
    public void AtMidnight_ItSaysWhatTheDayWasSettledBy_AndASaveKeepsIt()
    {
        var w = IndustryTests.IndustryTown(IndustryKind.Manufacturing);
        IndustryTests.Ticks(w, 24 * Hour + 18 * Hour);
        Assert.Equal(0, w.Clock.MinuteOfDay);
        var firms = w.Buildings.Where(b => b is { Zone: ZoneType.Industrial, Abandoned: false, Occupants: > 0 }).ToList();
        Assert.NotEmpty(firms);
        Assert.Contains(firms, b => b!.LastDay.Commute > 0);
        Assert.All(firms, b =>
        {
            Assert.Equal(b!.Attendance, b.LastDay.Attendance ?? 1, 2);
            Assert.Equal(b.CommuteYesterday, b.LastDay.Commute, 1);
            Assert.Equal(b.CameByYesterday, b.LastDay.StaffBy());
            Assert.Equal(b.FreightRatio, b.LastDay.FreightRatio ?? 1, 1);
        });
        IndustryTests.Ticks(w, 11 * Hour + Hour / 2);
        var l = SaveGame.Load(new MemoryStream(Saved(w)));
        foreach (var b in w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned }))
        {
            var o = l.Buildings[b!.Id]!.LastDay;
            Assert.Equal((b.LastDay.Attendance, b.LastDay.Commute, b.LastDay.FreightRatio), (o.Attendance, o.Commute, o.FreightRatio));
        }
    }

    [Fact]
    public void ASaveWithoutHours_StartsWithYesterday()
    {
        var saved = Saved(DemoSave.Load(DemoSize.Small));
        var json = JsonNode.Parse(saved)!;
        foreach (var d in json["Buildings"]!.AsArray()) { d!.AsObject().Remove("Hours"); d.AsObject().Remove("HoursRead"); }
        var bare = System.Text.Encoding.UTF8.GetBytes(json.ToJsonString());
        var b = SaveGame.Load(new MemoryStream(bare)).BuildingOn(new(29, 84))!;
        Assert.InRange(b.LastDay.Attendance!.Value, b.Attendance - 0.02f, b.Attendance + 0.02f);
        Assert.Equal(b.CommuteYesterday, b.LastDay.Commute, 1);
        // the lorries of this morning count as well
        Assert.InRange(b.LastDay.FreightRatio!.Value, b.FreightRatio - 0.25f, b.FreightRatio + 0.25f);
        var (plain, without) = (saved.Length, bare.Length);
        Assert.True(plain < without * 1.6, $"{plain} against {without}");
        Console.WriteLine($"SAVE {plain} against {without}");
    }
}
