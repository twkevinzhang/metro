namespace OpenCity.Sim.Tests;

public class TaxTests
{
    private static readonly TaxBase Home = new(ZoneType.Residential, IndustryKind.None, Low: false, Occupants: 1000, Arrivals: 0, LandTier: 2, Education: 0, JobFactor: 1, Trade: 1, Campus: false);
    private static readonly TaxBase Mall = Home with { Zone = ZoneType.Commercial, Arrivals = 1000 };
    private static readonly TaxBase Firm = Mall with { Zone = ZoneType.Industrial, Industry = IndustryKind.Electronics, JobFactor = 2.2f };

    [Fact]
    public void ANewCity_ChargesTheUsualRate()
    {
        var b = new Budget();
        Assert.Equal((9, 9, 9), (b.TaxR, b.TaxC, b.TaxI));
    }

    [Fact]
    public void Homes_PayForWhoLivesThere_Workplaces_ForWhoCame()
    {
        var b = new Budget();
        Assert.Equal(1_125, b.TaxOf(Home)); // 1000 × 0.125 × 9
        Assert.Equal(4_410, b.TaxOf(Mall)); // 1000 × 0.49 × 9
        Assert.Equal(b.TaxOf(Mall with { Occupants = 400, Arrivals = 400 }), b.TaxOf(Mall with { Arrivals = 400 }));
        // somebody who came in the morning and lost the job since does not count
        Assert.Equal(b.TaxOf(Mall with { Occupants = 400, Arrivals = 400 }), b.TaxOf(Mall with { Occupants = 400 }));
    }

    [Fact]
    public void EveryKindOfIndustry_PaysTheUsualRate_ByWhatItsJobsPay()
    {
        var b = new Budget();
        foreach (var k in new[] { IndustryKind.Manufacturing, IndustryKind.Logistics, IndustryKind.Electronics, IndustryKind.Headquarters }) Assert.Equal(9, b.Tax(k));
        Assert.Equal(9_702, b.TaxOf(Firm), 1.0); // 1000 × 0.49 × 9 × 2.2
    }

    [Fact]
    public void NobodyCanSetTaxes()
    {
        Assert.Null(typeof(Budget).GetMethod("SetTax"));
        Assert.Null(typeof(Budget).GetMethod("SetIndustryTax"));
        Assert.Null(typeof(TaxRules).GetMethod("Pressure"));
        Assert.Null(typeof(TaxRules).GetField("MaxRate"));
        Assert.False(typeof(Budget).GetField("TaxR") is { IsInitOnly: false, IsLiteral: false });
        Assert.False(typeof(Budget).GetField("TaxC") is { IsInitOnly: false, IsLiteral: false });
    }

    [Theory]
    [InlineData(1, 0.7)]
    [InlineData(2, 1)]
    [InlineData(3, 1.3)]
    public void BetterLand_PaysMore(int tier, double factor)
    {
        var b = new Budget();
        foreach (var it in new[] { Home, Mall, Firm }) Assert.Equal(b.TaxOf(it) * factor, b.TaxOf(it with { LandTier = tier }), 1.0);
    }

    [Fact]
    public void LowDensity_Schooling_AndCustomers_AddToTheTax()
    {
        var b = new Budget();
        Assert.Equal(1_125 * 1.4, b.TaxOf(Home with { Low = true }), 1.0);
        Assert.Equal(4_410 * 1.4, b.TaxOf(Mall with { Low = true }), 1.0);
        Assert.Equal(1_125 * 1.3, b.TaxOf(Home with { Education = 1 }), 1.0);
        Assert.Equal(4_410 * 1.2, b.TaxOf(Mall with { Education = 1 }), 1.0);
        Assert.Equal(4_410 * 1.5, b.TaxOf(Mall with { Trade = 1.5f }), 1.0);
    }

    [Fact]
    public void ACampusNearby_AddsToWhatElectronicsAndHeadquartersPay_Once()
    {
        var b = new Budget();
        var plain = b.TaxOf(Firm);
        Assert.Equal(plain * 1.2, b.TaxOf(Firm with { Campus = true }), 1.0);
        var office = Firm with { Industry = IndustryKind.Headquarters, JobFactor = 3 };
        Assert.Equal(b.TaxOf(office) * 1.2, b.TaxOf(office with { Campus = true }), 1.0);
        var factory = Firm with { Industry = IndustryKind.Manufacturing, JobFactor = 1 };
        Assert.Equal(b.TaxOf(factory), b.TaxOf(factory with { Campus = true }));
        Assert.Equal(b.TaxOf(Mall), b.TaxOf(Mall with { Campus = true }));
        Assert.Equal(b.TaxOf(Home), b.TaxOf(Home with { Campus = true }));
    }
}
