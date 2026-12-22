namespace OpenCity.Sim;

/// <summary>The figures loans, bonds and bankruptcy go by.</summary>
public static class FinanceSpecs
{
    public const long StartMoney = 100_000;
    public const int LoanAmount = 50_000;
    public const int MaxLoans = 3;
    public const double LoanDailyInterest = 0.001;
    /// <summary>Days in a row the books may close below zero before the city is bankrupt.</summary>
    public const int BankruptDays = 5;
    /// <summary>A construction bond is paid back in equal parts over this many days, with this much interest in all.</summary>
    public const int BondDays = 30;
    public const double BondInterest = 0.15;
    /// <summary>All bonds together may owe at most this many times yesterday's income.</summary>
    public const int BondCapIncomeMultiple = 15;
    /// <summary>How many days back the cash history goes.</summary>
    public const int HistoryDays = 365;
}
