namespace OpenCity.Sim.Tests;

public class FirmRulesTests
{
    private static readonly FirmDay Good = new(IndustryKind.Logistics, HasUtilities: true, TaxRate: 9, Staff: 10, Attendance: 1f, FreightRatio: 1f);

    [Theory]
    [InlineData(10, 4, ExitReason.Attendance)]
    [InlineData(10, 5, ExitReason.None)]
    [InlineData(0, 0, ExitReason.None)] // hired after the morning: nobody was due
    public void FirmLeaves_WhenTooFewGetToWork(int due, int arrived, ExitReason why) =>
        Assert.Equal(why, FirmRules.ExitReasonOf(Good with { Attendance = new WorkDay(due, arrived, 0, 0).Attendance }));

    [Fact]
    public void ExitReason_FollowsTheWorstTroubleFirst()
    {
        var day = Good;
        Assert.Equal(ExitReason.None, FirmRules.ExitReasonOf(day));
        day = day with { FreightRatio = 4f };
        Assert.Equal(ExitReason.Freight, FirmRules.ExitReasonOf(day));
        day = day with { Attendance = 0.49f };
        Assert.Equal(ExitReason.Attendance, FirmRules.ExitReasonOf(day));
        Assert.Equal(ExitReason.Freight, FirmRules.ExitReasonOf(day with { Staff = 0 })); // nobody works there who could stay away
        day = day with { TaxRate = 14 };
        Assert.Equal(ExitReason.Tax, FirmRules.ExitReasonOf(day));
        Assert.Equal(ExitReason.Utilities, FirmRules.ExitReasonOf(day with { HasUtilities = false }));
    }

    [Theory]
    [InlineData(IndustryKind.Manufacturing, 14)]
    [InlineData(IndustryKind.Logistics, 13)]
    [InlineData(IndustryKind.Electronics, 12)]
    [InlineData(IndustryKind.Headquarters, 11)]
    public void FirmBearsTaxUpToWhatItsKindTolerates(IndustryKind kind, int rate)
    {
        Assert.Equal(ExitReason.None, FirmRules.ExitReasonOf(Good with { Kind = kind, TaxRate = rate }));
        Assert.Equal(ExitReason.Tax, FirmRules.ExitReasonOf(Good with { Kind = kind, TaxRate = rate + 1 }));
    }

    [Theory]
    [InlineData(IndustryKind.None, 0, 1f, 1f, IndustryBlock.NotIndustry)]
    [InlineData(IndustryKind.Manufacturing, int.MaxValue, 0f, 0f, IndustryBlock.None)]
    [InlineData(IndustryKind.Logistics, 30, 0f, 0f, IndustryBlock.None)]
    [InlineData(IndustryKind.Logistics, 31, 0f, 0f, IndustryBlock.Highway)]
    [InlineData(IndustryKind.Electronics, 99, 0.39f, 0f, IndustryBlock.Education)]
    [InlineData(IndustryKind.Electronics, 99, 0.4f, 0f, IndustryBlock.None)]
    [InlineData(IndustryKind.Headquarters, 99, 0.74f, 1f, IndustryBlock.Education)]
    [InlineData(IndustryKind.Headquarters, 99, 0.75f, 0.59f, IndustryBlock.LandValue)]
    [InlineData(IndustryKind.Headquarters, 99, 0.75f, 0.6f, IndustryBlock.None)]
    public void EachKindAsksForSomethingElse(IndustryKind kind, int highway, float education, float landValue, IndustryBlock why) =>
        Assert.Equal(why, FirmRules.BlockOf(kind, highway, education, landValue));

    [Fact]
    public void OnlyHeadquartersInASchooledCity_AskWhatTheLandIsWorth()
    {
        Assert.True(FirmRules.JudgesLand(IndustryKind.Headquarters, 0.75f));
        Assert.False(FirmRules.JudgesLand(IndustryKind.Headquarters, 0.74f));
        Assert.False(FirmRules.JudgesLand(IndustryKind.Electronics, 1f));
    }

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(30f, 1f)]
    [InlineData(52.5f, 0.5f)]
    [InlineData(75f, 0f)]
    [InlineData(120f, 0f)]
    public void CommuteScore_IsLinearBetween30And75(float minutes, float score) => Assert.Equal(score, FirmRules.CommuteScore(minutes), 3);

    [Theory]
    [InlineData(1f, 1f)]
    [InlineData(1.5f, 1f)]
    [InlineData(2.75f, 0.5f)]
    [InlineData(4f, 0f)]
    [InlineData(9f, 0f)]
    public void FreightScore_IsLinearBetween1_5And4(float ratio, float score) => Assert.Equal(score, FirmRules.FreightScore(ratio), 3);

    [Fact]
    public void Capacity_GoesByKindAndLevel()
    {
        Assert.Equal(400, FirmSpecs.Capacity(IndustryKind.Headquarters, 3));
        Assert.Equal(6, FirmSpecs.Capacity(IndustryKind.Logistics, 1));
        Assert.Equal(64, FirmSpecs.Capacity(IndustryKind.Electronics, 2));
    }
}
