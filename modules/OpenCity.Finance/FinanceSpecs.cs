namespace OpenCity.Sim;

/// <summary>The figures loans, bonds and bankruptcy go by.</summary>
public static class FinanceSpecs
{
    public const long StartMoney = 100_000;
    public const int LoanAmount = 50_000;
    public const double LoanDailyInterest = 0.001;
    /// <summary>Days in a row the books may close below zero before the city is bankrupt.</summary>
    public const int BankruptDays = 5;
    /// <summary>A construction bond is paid back in equal parts over this many days, with this much interest in all.</summary>
    public const int BondDays = 30;
    public const double BondInterest = 0.15;
    /// <summary>All bonds together may owe at most this many times yesterday's income.</summary>
    public const int BondCapIncomeMultiple = 15;
    /// <summary>
    /// The larger the city, the dearer everything in it is to keep up: so many residents add once more what it costs in an empty one.
    /// Metro and buses are left out, they cost plenty as it is.
    /// </summary>
    public const int UpkeepResidents = 5_000;
    public static double UpkeepFactor(int residents) => 1 + residents / (double)UpkeepResidents;

    /// <summary>Upkeep also goes up by this many percent a day, whatever the size of the city, until so many days have passed.</summary>
    public const int InflationPercent = 1, InflationDays = 60;
    /// <param name="day">Of the calendar as the player sees it: the first is 1.</param>
    public static double Inflation(int day) => 1 + Math.Clamp(day, 0, InflationDays) * InflationPercent / 100.0;

    /// <summary>How many days back the cash history goes.</summary>
    public const int HistoryDays = 365;
}
