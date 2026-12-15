namespace OpenCity.Sim;

public sealed class Budget
{
    public long Money = Specs.StartMoney;
    public int TaxR = 9, TaxC = 9;
    /// <summary>Tax rate of each kind of industry, by <see cref="IndustryKind"/>.</summary>
    public readonly int[] IndustryTax = [9, 9, 9, 9, 9];
    /// <summary>The factories' rate, for callers that know one industrial tax only.</summary>
    public int TaxI => IndustryTax[(int)IndustryKind.Manufacturing];
    public int Loans;
    public int NegativeDays;
    public bool Bankrupt;
    public readonly List<long> DailyHistory = [];
    public long LastIncome, LastExpense;
    /// <summary>Amusement park tickets sold over the last full day (part of <see cref="LastIncome"/>).</summary>
    public long LastTickets;

    public int Tax(ZoneType z) => z switch
    {
        ZoneType.Residential => TaxR,
        ZoneType.Commercial => TaxC,
        ZoneType.Industrial => TaxI,
        _ => 0,
    };

    public int Tax(IndustryKind k) => IndustryTax[(int)k];

    public void SetIndustryTax(IndustryKind k, int percent)
    {
        if (k != IndustryKind.None) IndustryTax[(int)k] = Math.Clamp(percent, 0, 20);
    }

    public void SetTax(ZoneType z, int percent)
    {
        percent = Math.Clamp(percent, 0, 20);
        switch (z)
        {
            case ZoneType.Residential: TaxR = percent; break;
            case ZoneType.Commercial: TaxC = percent; break;
            case ZoneType.Industrial: Array.Fill(IndustryTax, percent); break;
        }
    }

    public bool TrySpend(long amount)
    {
        if (amount > Money) return false;
        Money -= amount;
        return true;
    }

    /// <summary>Applies one day's books; returns true if this settle made the city bankrupt.</summary>
    public bool Settle(long income, long expense)
    {
        LastIncome = income;
        LastExpense = expense + (long)Math.Round(Loans * Specs.LoanAmount * Specs.LoanDailyInterest);
        Money += LastIncome - LastExpense;
        DailyHistory.Add(Money);
        if (DailyHistory.Count > 365) DailyHistory.RemoveAt(0);
        NegativeDays = Money < 0 && Loans >= Specs.MaxLoans ? NegativeDays + 1 : 0;
        if (NegativeDays >= Specs.BankruptDays && !Bankrupt)
        {
            Bankrupt = true;
            return true;
        }
        return false;
    }

    public bool TakeLoan()
    {
        if (Loans >= Specs.MaxLoans) return false;
        Loans++;
        Money += Specs.LoanAmount;
        return true;
    }

    public bool RepayLoan()
    {
        if (Loans == 0 || Money < Specs.LoanAmount) return false;
        Loans--;
        Money -= Specs.LoanAmount;
        return true;
    }
}
