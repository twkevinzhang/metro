namespace OpenCity.Sim.Tests;

public class HomeValueTests
{
    private static HomeDay Close(float minutes, int commutes = 1, float penalty = 0, float gap = 0, float education = 0) =>
        HomeValue.CloseDay(new WorkDay(0, 0, minutes * commutes, commutes), penalty, gap, education);

    [Fact]
    public void NobodyCommuted_NothingIsLearned()
    {
        var day = HomeValue.CloseDay(new WorkDay(0, 0, 0, 0), 0.35f, 0.2f, 1);
        Assert.Null(day.Earned);
        Assert.Equal((0f, false), (day.Commute, day.Bad));
    }

    [Theory]
    [InlineData(75, false)]
    [InlineData(76, true)]
    [InlineData(80, true)]
    public void ALongCommute_IsABadDay(float minutes, bool bad)
    {
        var day = Close(minutes, commutes: 4);
        Assert.Equal((minutes, bad), (day.Commute, day.Bad));
    }

    [Fact]
    public void AHome_IsWorthAShortCommute()
    {
        Assert.Equal(1.15f - 30 / 60f, Close(30).Earned);
        Assert.True(Close(10).Earned > Close(40).Earned);
        Assert.True(Close(90).Earned < 0); // whoever values the land knows the bounds
    }

    [Fact]
    public void Schools_AddValue_BadServicesTakeIt()
    {
        Assert.Equal(1.15f - 30 / 60f + 0.1f, Close(30, education: 1).Earned);
        Assert.Equal(1.15f - 30 / 60f - 0.15f, Close(30, penalty: 0.15f).Earned);
    }

    [Fact]
    public void Penalties_ComeOffOneAfterTheOther()
    {
        const float penalty = 0.15f + 0.2f;
        var differs = 0;
        for (var gap = 0.01f; gap < 0.4f; gap += 0.013f)
        {
            Assert.Equal(1.15f - 30 / 60f - penalty - gap + 0.1f * 0.5f, Close(30, penalty: penalty, gap: gap, education: 0.5f).Earned);
            if (1.15f - 30 / 60f - penalty - gap != 1.15f - 30 / 60f - (penalty + gap)) differs++;
        }
        Assert.True(differs > 0); // otherwise this would say nothing about the order
    }

    [Theory]
    [InlineData(true, 8, 14, 24)]
    [InlineData(false, 8, 40, 160)]
    public void Capacity_PerLevel(bool low, int one, int two, int three) =>
        Assert.Equal((one, two, three), (HomeSpecs.Capacity(1, low), HomeSpecs.Capacity(2, low), HomeSpecs.Capacity(3, low)));
}
