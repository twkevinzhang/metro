namespace OpenCity.Sim.Tests;

public class BudgetTests
{
    [Fact]
    public void Upkeep_GrowsWithTheCity()
    {
        Assert.Equal(1, FinanceSpecs.UpkeepFactor(0));
        Assert.Equal(2, FinanceSpecs.UpkeepFactor(5_000));
        Assert.Equal(11, FinanceSpecs.UpkeepFactor(50_000));
    }

    [Fact]
    public void Upkeep_GoesUpEveryDay_UntilTheSixtieth()
    {
        Assert.Equal(1.01, FinanceSpecs.Inflation(1), 1e-9);
        Assert.Equal(1.59, FinanceSpecs.Inflation(59), 1e-9);
        Assert.Equal(1.6, FinanceSpecs.Inflation(60), 1e-9);
        Assert.Equal(1.6, FinanceSpecs.Inflation(500), 1e-9);
    }

    [Fact]
    public void DailySettle_AddsTaxMinusUpkeep()
    {
        var b = new Budget { Money = 1000 };
        b.Settle(500, 200);
        Assert.Equal(1300, b.Money);
        Assert.Single(b.DailyHistory);
    }

    [Fact]
    public void NobodyCanBorrow()
    {
        Assert.Null(typeof(Budget).GetMethod("TakeLoan"));
        Assert.Null(typeof(FinanceSpecs).GetField("MaxLoans"));
    }

    [Fact]
    public void OldLoans_StillCostInterest_AndCanBePaidBack()
    {
        var b = new Budget { Money = 60_000, Loans = 2 };
        b.Settle(0, 0);
        Assert.Equal(59_900, b.Money); // 0.1% of 100,000
        Assert.True(b.RepayLoan());
        Assert.Equal((1, 9_900), (b.Loans, b.Money));
        Assert.False(b.RepayLoan()); // not enough left for the other
        Assert.Equal(1, b.Loans);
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
    public void CashBackAboveZero_ResetsTheCount()
    {
        var b = new Budget { Money = -1 };
        for (var i = 0; i < 4; i++) b.Settle(0, 0);
        b.Money += 50_000;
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
    public void WhatTheHoursPaidIn_ComesOffAtMidnight()
    {
        var b = new Budget { Money = 0, LastIncome = 2_410, LastExpense = 0 };
        for (var h = 1; h < 24; h++) b.PayHour();
        Assert.Equal((2_300, 2_300), (b.Money, b.PaidToday)); // 23 hours of 100, the odd 10 left for midnight
        b.Settle(5_000, 1_000);
        Assert.Equal((4_000, 0), (b.Money, b.PaidToday));
    }

    [Fact]
    public void ALoan_CostsItsInterestEveryDay()
    {
        var b = new Budget { Money = 0, Loans = 2 };
        b.Settle(0, 0);
        Assert.Equal(100, b.LastExpense); // 0.1% of 100,000
    }

    [Fact]
    public void EventTakings_AreTheCitysAtOnce_AndNoPartOfTheDaysIncome()
    {
        var b = new Budget { Money = 1_000, LastIncome = 2_400 };
        b.TakeEvent(500);
        b.TakeEvent(300);
        Assert.Equal((1_800, 800, 0), (b.Money, b.EventsToday, b.LastEvents));
        b.PayHour(); // the hours go by what the taxes brought yesterday, not by a show
        Assert.Equal(1_900, b.Money);
        b.Settle(2_400, 0);
        Assert.Equal((4_200, 0, 800), (b.Money, b.EventsToday, b.LastEvents));
        // what may be borrowed goes by taxes alone: one good night must not open the vaults
        Assert.Equal(2_400, b.LastIncome);
        b.Settle(2_400, 0);
        Assert.Equal(0, b.LastEvents);
    }

    [Fact]
    public void EventTakings_ComeBackFromASave()
    {
        var b = new Budget();
        b.Restore(Saved() with { EventsToday = 70, LastEvents = 900 });
        Assert.Equal((70, 900), (b.EventsToday, b.LastEvents));
        b = new Budget();
        b.Restore(Saved());
        Assert.Equal((0, 0), (b.EventsToday, b.LastEvents));
    }

    private static SavedBudget Saved(int[]? industryTaxes = null, long[][]? bonds = null) =>
        new(Money: 1_234, Taxes: [7, 8, 13], industryTaxes, Loans: 2, NegativeDays: 3, Bankrupt: false, LastIncome: 500, LastExpense: 200, bonds, History: [10, 20]);

    [Fact]
    public void Restore_BringsTheBooksBack()
    {
        var b = new Budget();
        b.Restore(Saved([0, 10, 5, 12, 11], [[23_000, 7], [0, 5], [40, 0]]));
        Assert.Equal((1_234, 2, 3, false), (b.Money, b.Loans, b.NegativeDays, b.Bankrupt));
        Assert.Equal((500, 200), (b.LastIncome, b.LastExpense));
        var bond = Assert.Single(b.Bonds); // one that is paid off, or owes nothing, is no bond
        Assert.Equal((23_000, 7), (bond.Daily, bond.DaysLeft));
        Assert.Equal([10, 20], b.DailyHistory);
    }

    [Fact]
    public void Restore_OfAnOldSave_KnowsNoBonds()
    {
        var b = new Budget();
        b.Restore(Saved());
        Assert.Empty(b.Bonds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OldSave_WithItsOwnTaxRates_LoadsAtTheUsualRate(bool perKind)
    {
        var b = new Budget();
        b.Restore(Saved(perKind ? [0, 10, 5, 12, 11] : null)); // homes 7, shops 8, industry 13
        Assert.Equal((9, 9, 9), (b.TaxR, b.TaxC, b.TaxI));
        foreach (var k in new[] { IndustryKind.Manufacturing, IndustryKind.Logistics, IndustryKind.Electronics, IndustryKind.Headquarters }) Assert.Equal(9, b.Tax(k));
    }
}
