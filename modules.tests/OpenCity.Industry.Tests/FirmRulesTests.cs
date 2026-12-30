namespace OpenCity.Sim.Tests;

public class FirmRulesTests
{
    [Theory]
    [InlineData(IndustryKind.None, 0, IndustryBlock.NotIndustry)]
    [InlineData(IndustryKind.Manufacturing, 0, IndustryBlock.None)]
    [InlineData(IndustryKind.Logistics, 0, IndustryBlock.None)]
    [InlineData(IndustryKind.Electronics, 15, IndustryBlock.Education)]
    [InlineData(IndustryKind.Electronics, 16, IndustryBlock.None)]
    [InlineData(IndustryKind.Headquarters, 29, IndustryBlock.Education)]
    [InlineData(IndustryKind.Headquarters, 30, IndustryBlock.None)]
    public void EachKindAsksForItsOwnPeople(IndustryKind kind, int hireable, IndustryBlock why) => Assert.Equal(why, FirmRules.BlockOf(kind, hireable));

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
    [InlineData(2.25f, 0.5f)]
    [InlineData(3f, 0f)]
    [InlineData(9f, 0f)]
    public void FreightScore_IsLinearBetween1_5And3(float ratio, float score) => Assert.Equal(score, FirmRules.FreightScore(ratio), 3);

    [Fact]
    public void Capacity_GoesByKindAndLevel()
    {
        Assert.Equal(400, FirmSpecs.Capacity(IndustryKind.Headquarters, 3));
        Assert.Equal(6, FirmSpecs.Capacity(IndustryKind.Logistics, 1));
        Assert.Equal(64, FirmSpecs.Capacity(IndustryKind.Electronics, 2));
    }

    /// <summary>Full buildings of level 3, by what a mall's 80 staff pay when it is packed (half as much again as by their number).</summary>
    [Fact]
    public void EveryFirm_PaysMoreThanAMall()
    {
        foreach (var k in new[] { IndustryKind.Manufacturing, IndustryKind.Logistics, IndustryKind.Electronics, IndustryKind.Headquarters })
            Assert.True(FirmSpecs.Capacity(k, 3) * FirmSpecs.TaxFactor(k) > 80 * 1.5f, $"{k}: {FirmSpecs.Capacity(k, 3) * FirmSpecs.TaxFactor(k)}");
    }
}
