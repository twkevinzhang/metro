namespace OpenCity.Sim;

/// <summary>A city's books as a save holds them. Saves from before each industry had its own rate, or from before bonds, have null there.</summary>
/// <param name="Taxes">Rates of homes, shops and industry.</param>
/// <param name="IndustryTaxes">Rate of each kind of industry, by <see cref="IndustryKind"/>.</param>
/// <param name="Bonds">Daily payment and days left of each.</param>
public readonly record struct SavedBudget(long Money, int[] Taxes, int[]? IndustryTaxes, int Loans, int NegativeDays, bool Bankrupt,
    long LastIncome, long LastExpense, IEnumerable<long[]>? Bonds, IEnumerable<long> History);

/// <summary>The city's purse: tax rates, what buildings pay, loans and bonds, and the books closed every midnight.</summary>
public sealed class Budget
{
    public long Money = FinanceSpecs.StartMoney;
    public int TaxR = TaxRules.NeutralRate, TaxC = TaxRules.NeutralRate;
    /// <summary>Tax rate of each kind of industry, by <see cref="IndustryKind"/>.</summary>
    public readonly int[] IndustryTax = [TaxRules.NeutralRate, TaxRules.NeutralRate, TaxRules.NeutralRate, TaxRules.NeutralRate, TaxRules.NeutralRate];
    /// <summary>The factories' rate, for callers that know one industrial tax only.</summary>
    public int TaxI => IndustryTax[(int)IndustryKind.Manufacturing];
    public int Loans;
    public int NegativeDays;
    public bool Bankrupt;
    public readonly List<long> DailyHistory = [];
    public long LastIncome, LastExpense;
    /// <summary>Amusement park tickets sold over the last full day (part of <see cref="LastIncome"/>).</summary>
    public long LastTickets;
    /// <summary>What the hours since midnight have already paid in, on account of yesterday's books.</summary>
    public long PaidToday;

    /// <summary>A debt that paid for one construction: the same sum every day until it is gone.</summary>
    public sealed class Bond
    {
        public long Daily;
        public int DaysLeft;
    }

    public readonly List<Bond> Bonds = [];
    public long BondOutstanding => Bonds.Sum(b => b.Daily * b.DaysLeft);
    public long BondDaily => Bonds.Sum(b => b.Daily);
    /// <summary>The part of <see cref="BondOutstanding"/> that was borrowed, without the interest.</summary>
    public long BondPrincipal => (long)Math.Round(BondOutstanding / (1 + FinanceSpecs.BondInterest));
    /// <summary>The dearest thing the city could still pay for with a bond.</summary>
    public long BondRoom => Math.Max(0, LastIncome * FinanceSpecs.BondCapIncomeMultiple - BondPrincipal);

    /// <summary>What a bond for this amount costs per day.</summary>
    public static long BondPayment(long amount) => (long)Math.Ceiling(Math.Round(amount * (1 + FinanceSpecs.BondInterest) / FinanceSpecs.BondDays, 4));

    public bool CanIssueBond(long amount) => amount > 0 && amount <= BondRoom;

    /// <summary>Takes on a bond for this amount. The money goes straight into what is being built, so cash is untouched.</summary>
    public bool IssueBond(long amount)
    {
        if (!CanIssueBond(amount)) return false;
        Bonds.Add(new Bond { Daily = BondPayment(amount), DaysLeft = FinanceSpecs.BondDays });
        return true;
    }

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
        if (k != IndustryKind.None) IndustryTax[(int)k] = Math.Clamp(percent, 0, TaxRules.MaxRate);
    }

    public void SetTax(ZoneType z, int percent)
    {
        percent = Math.Clamp(percent, 0, TaxRules.MaxRate);
        switch (z)
        {
            case ZoneType.Residential: TaxR = percent; break;
            case ZoneType.Commercial: TaxC = percent; break;
            case ZoneType.Industrial: Array.Fill(IndustryTax, percent); break;
        }
    }

    /// <summary>What a building pays for the day so far: its people or the staff who came, at its rate, by what its land is worth; a mall also by how many customers it has.</summary>
    public long TaxOf(in TaxBase b)
    {
        var land = TaxRules.LandTax[b.LandTier - 1];
        var density = b.Low ? TaxRules.LowDensityFactor : 1f;
        if (b.Zone == ZoneType.Residential)
            return (long)(b.Occupants * TaxRules.PerResident * TaxR * density * land * (1 + TaxRules.EducationHomeTax * b.Education));
        var present = Math.Min(b.Arrivals, b.Occupants);
        var rate = b.Industry != IndustryKind.None ? Tax(b.Industry) * b.JobFactor : Tax(b.Zone) * density;
        var campus = b.Campus && TaxRules.OnCampus(b.Industry) ? TaxRules.CampusTax : 1f;
        return (long)(present * TaxRules.PerStaff * rate * land * (1 + TaxRules.EducationJobTax * b.Education) * b.Trade * campus);
    }

    public bool TrySpend(long amount)
    {
        if (amount > Money) return false;
        Money -= amount;
        return true;
    }

    /// <summary>Each hour pays in a 24th of yesterday's result, so the purse moves all day; midnight settles the difference.</summary>
    public void PayHour()
    {
        var share = (LastIncome - LastExpense) / 24;
        Money += share;
        PaidToday += share;
    }

    /// <summary>Applies one day's books; returns true if this settle made the city bankrupt.</summary>
    public bool Settle(long income, long expense)
    {
        LastIncome = income;
        LastExpense = expense + (long)Math.Round(Loans * FinanceSpecs.LoanAmount * FinanceSpecs.LoanDailyInterest) + BondDaily;
        foreach (var b in Bonds) b.DaysLeft--;
        Bonds.RemoveAll(b => b.DaysLeft <= 0);
        Money += LastIncome - LastExpense - PaidToday;
        PaidToday = 0;
        DailyHistory.Add(Money);
        if (DailyHistory.Count > FinanceSpecs.HistoryDays) DailyHistory.RemoveAt(0);
        NegativeDays = Money < 0 ? NegativeDays + 1 : 0;
        if (NegativeDays >= FinanceSpecs.BankruptDays && !Bankrupt)
        {
            Bankrupt = true;
            return true;
        }
        return false;
    }

    public bool TakeLoan()
    {
        if (Loans >= FinanceSpecs.MaxLoans) return false;
        Loans++;
        Money += FinanceSpecs.LoanAmount;
        return true;
    }

    public bool RepayLoan()
    {
        if (Loans == 0 || Money < FinanceSpecs.LoanAmount) return false;
        Loans--;
        Money -= FinanceSpecs.LoanAmount;
        return true;
    }

    /// <summary>Takes over the books of a saved city.</summary>
    public void Restore(in SavedBudget d)
    {
        Money = d.Money;
        (TaxR, TaxC) = (d.Taxes[0], d.Taxes[1]);
        SetTax(ZoneType.Industrial, d.Taxes[2]);
        if (d.IndustryTaxes is { } rates && rates.Length == IndustryTax.Length)
            for (var k = 1; k < rates.Length; k++) SetIndustryTax((IndustryKind)k, rates[k]);
        Loans = d.Loans;
        NegativeDays = d.NegativeDays;
        Bankrupt = d.Bankrupt;
        (LastIncome, LastExpense) = (d.LastIncome, d.LastExpense);
        foreach (var bond in d.Bonds ?? [])
            if (bond is [> 0, > 0]) Bonds.Add(new Bond { Daily = bond[0], DaysLeft = (int)bond[1] });
        DailyHistory.AddRange(d.History);
    }
}
