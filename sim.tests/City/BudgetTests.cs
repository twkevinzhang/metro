using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class BudgetTests
{
    [Fact]
    public void DailySettle_AddsTaxMinusUpkeep()
    {
        var b = new Budget { Money = 1000 };
        b.Settle(500, 200);
        Assert.Equal(1300, b.Money);
        Assert.Single(b.DailyHistory);
    }

    [Fact]
    public void TakeLoan_Adds50000_MaxThree()
    {
        var b = new Budget { Money = 0 };
        Assert.True(b.TakeLoan());
        Assert.True(b.TakeLoan());
        Assert.True(b.TakeLoan());
        Assert.False(b.TakeLoan());
        Assert.Equal(150_000, b.Money);
    }

    [Fact]
    public void FiveDaysNegative_Bankrupt_WhateverTheLoans()
    {
        var b = new Budget { Money = -1 };
        for (var i = 0; i < 4; i++) Assert.False(b.Settle(0, 0));
        Assert.True(b.Settle(0, 0));
        Assert.True(b.Bankrupt);
    }

    [Fact]
    public void LoanThatLiftsCashAboveZero_ResetsTheCount()
    {
        var b = new Budget { Money = -1 };
        for (var i = 0; i < 4; i++) b.Settle(0, 0);
        b.TakeLoan();
        Assert.False(b.Settle(0, 0));
        Assert.Equal(0, b.NegativeDays);
    }

    [Fact]
    public void Bond_IsRepaidOverThirtyDays_WithFifteenPercent()
    {
        var b = new Budget { Money = 0, LastIncome = 100_000 };
        Assert.True(b.IssueBond(600_000));
        Assert.Equal(0, b.Money);
        Assert.Equal(23_000, b.BondDaily); // 600,000 × 1.15 / 30
        b.Settle(100_000, 0);
        Assert.Equal(77_000, b.Money);
        Assert.Equal(23_000, b.LastExpense);
        for (var i = 0; i < 29; i++) b.Settle(100_000, 0);
        Assert.Empty(b.Bonds);
        Assert.Equal(0, b.BondDaily);
    }

    [Fact]
    public void Bond_CappedAtFifteenTimesYesterdaysIncome()
    {
        var b = new Budget { LastIncome = 10_000 }; // room 150,000
        // the cap is on what was borrowed, without the interest, so it compares with a price
        Assert.True(b.CanIssueBond(150_000));
        Assert.False(b.CanIssueBond(150_001));
        Assert.True(b.IssueBond(90_000));
        Assert.Equal(60_000, b.BondRoom);
        Assert.True(b.CanIssueBond(60_000));
        Assert.False(b.CanIssueBond(60_001));
        for (var i = 0; i < 10; i++) b.Settle(10_000, 0);
        Assert.Equal(90_000, b.BondRoom); // a third of it paid back
    }

    [Fact]
    public void Bond_RefusedWhenThereWasNoIncome()
    {
        var b = new Budget { LastIncome = 0 };
        Assert.False(b.IssueBond(1_000));
        Assert.Empty(b.Bonds);
    }

    [Fact]
    public void HigherTax_LowersDemand()
    {
        var w = SimWorld.CreateNew(1);
        w.Budget.Money = 1_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(40, y), 4);
        for (var i = 0; i < SimWorld.CityStepTicks; i++) w.Step();
        var r0 = w.DemandR;
        w.Budget.SetTax(ZoneType.Residential, 20);
        for (var i = 0; i < SimWorld.CityStepTicks; i++) w.Step();
        Assert.True(w.DemandR < r0);
    }

    [Fact]
    public void SetIndustryTax_IsPerKind_AndClamped()
    {
        var b = new Budget();
        b.SetIndustryTax(IndustryKind.Electronics, 4);
        b.SetIndustryTax(IndustryKind.Headquarters, 99);
        Assert.Equal(4, b.Tax(IndustryKind.Electronics));
        Assert.Equal(20, b.Tax(IndustryKind.Headquarters));
        Assert.Equal(9, b.Tax(IndustryKind.Manufacturing));
    }

    [Fact]
    public void SetTaxIndustrial_SetsAllKinds()
    {
        var b = new Budget(); b.SetTax(ZoneType.Industrial, 12);
        foreach (var k in IndustrySpecs.All) Assert.Equal(12, b.Tax(k));
    }
}
