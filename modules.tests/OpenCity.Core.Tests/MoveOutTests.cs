namespace OpenCity.Sim.Tests;

public class MoveOutTests
{
    private static readonly DayAt Home = new(ZoneType.Residential, IndustryKind.None, HasUtilities: true, Staff: 8, Attendance: 0f, FreightRatio: 9f, Commute: 10f);
    private static readonly DayAt Shop = new(ZoneType.Commercial, IndustryKind.None, HasUtilities: true, Staff: 10, Attendance: 1f, FreightRatio: 9f, Commute: 44f);
    private static readonly DayAt Firm = new(ZoneType.Industrial, IndustryKind.Logistics, HasUtilities: true, Staff: 10, Attendance: 1f, FreightRatio: 1f, Commute: 44f);

    [Theory]
    [InlineData(0f, ExitReason.None)] // nobody commuted
    [InlineData(30f, ExitReason.None)]
    [InlineData(30.5f, ExitReason.Commute)]
    [InlineData(45f, ExitReason.Commute)]
    public void Residents_WantToMove_OverALongCommute_AndNothingElse(float commute, ExitReason why) =>
        Assert.Equal(why, MoveOut.ReasonOf(Home with { Commute = commute }));

    [Theory]
    [InlineData(10, 4, ExitReason.Attendance)]
    [InlineData(10, 5, ExitReason.None)]
    [InlineData(0, 0, ExitReason.None)] // hired after the morning: nobody was due
    public void AShop_WantsToMove_WhenFewerThanHalfGetToWork(int due, int arrived, ExitReason why) =>
        Assert.Equal(why, MoveOut.ReasonOf(Shop with { Attendance = new WorkDay(due, arrived, 0, 0).Attendance }));

    [Theory]
    [InlineData(10, 6, ExitReason.Attendance)]
    [InlineData(10, 7, ExitReason.None)]
    [InlineData(0, 0, ExitReason.None)]
    public void AFirm_WantsToMove_WhenFewerThanSevenInTenGetToWork(int due, int arrived, ExitReason why) =>
        Assert.Equal(why, MoveOut.ReasonOf(Firm with { Attendance = new WorkDay(due, arrived, 0, 0).Attendance }));

    [Fact]
    public void AFirm_IsTriedUnderAnotherFigure_AShopIsNot()
    {
        Assert.Equal(ExitReason.None, MoveOut.ReasonOf(Firm with { Attendance = 0.6f }, firmAttendance: 0.5f));
        Assert.Equal(ExitReason.None, MoveOut.ReasonOf(Shop with { Attendance = 0.6f }, firmAttendance: 0.9f));
    }

    [Fact]
    public void TheGravestReasonComesFirst()
    {
        var day = Firm;
        Assert.Equal(ExitReason.None, MoveOut.ReasonOf(day with { FreightRatio = 2.9f }));
        day = day with { FreightRatio = 3f };
        Assert.Equal(ExitReason.Freight, MoveOut.ReasonOf(day));
        day = day with { Attendance = 0.69f };
        Assert.Equal(ExitReason.Attendance, MoveOut.ReasonOf(day));
        Assert.Equal(ExitReason.Freight, MoveOut.ReasonOf(day with { Staff = 0 })); // nobody works there who could stay away
        Assert.Equal(ExitReason.Utilities, MoveOut.ReasonOf(day with { HasUtilities = false }));
    }

    [Fact]
    public void WithoutPowerOrWater_EverybodyWantsToMove()
    {
        Assert.Equal(ExitReason.Utilities, MoveOut.ReasonOf(Home with { HasUtilities = false, Commute = 45f }));
        Assert.Equal(ExitReason.Utilities, MoveOut.ReasonOf(Shop with { HasUtilities = false, Attendance = 0f }));
    }

    [Theory]
    [InlineData(ExitReason.Commute, 30f, 0f, 9f, true)]
    [InlineData(ExitReason.Commute, 31f, 1f, 1f, false)]
    [InlineData(ExitReason.Attendance, 99f, 0.7f, 9f, true)]
    [InlineData(ExitReason.Attendance, 0f, 0.69f, 1f, false)]
    [InlineData(ExitReason.Freight, 99f, 0f, 2.9f, true)]
    [InlineData(ExitReason.Freight, 0f, 1f, 3f, false)]
    [InlineData(ExitReason.Utilities, 99f, 0f, 9f, true)]
    public void WhatDroveThemOut_IsMended_WhateverElseIsWrong(ExitReason why, float commute, float attendance, float freight, bool mended)
    {
        var day = Firm with { Commute = commute, Attendance = attendance, FreightRatio = freight };
        Assert.Equal(mended, MoveOut.Mended(why, day));
        Assert.False(MoveOut.Mended(why, day with { HasUtilities = false }));
    }

    [Fact]
    public void AShopComesBack_WhenHalfTheStaffNearbyGetToWork() =>
        Assert.Equal((true, false), (MoveOut.Mended(ExitReason.Attendance, Shop with { Attendance = 0.5f }), MoveOut.Mended(ExitReason.Attendance, Shop with { Attendance = 0.49f })));
}
