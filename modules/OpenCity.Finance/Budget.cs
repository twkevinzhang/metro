namespace OpenCity.Sim;

/// <summary>A city's books as a save holds them. Saves from before bonds have null there.</summary>
/// <param name="Taxes">Rates of homes, shops and industry, from when they could be set: no longer taken up.</param>
/// <param name="IndustryTaxes">Likewise the rate of each kind of industry.</param>
/// <param name="Bonds">Daily payment and days left of each.</param>
/// <param name="EventsToday">What events have brought in since midnight, and over the last full day; 0 in saves from before there were events.</param>
public readonly record struct SavedBudget(long Money, int[] Taxes, int[]? IndustryTaxes, int Loans, int NegativeDays, bool Bankrupt,
    long LastIncome, long LastExpense, IEnumerable<long[]>? Bonds, IEnumerable<long> History, long EventsToday = 0, long LastEvents = 0);

/// <summary>The city's purse: what buildings pay, bonds, and the books closed every midnight.</summary>
public sealed class Budget
{
    public long Money = FinanceSpecs.StartMoney;
    /// <summary>What homes, shops and industry pay, in percent. Everybody pays the same rate, and nobody can change it.</summary>
    public int TaxR => TaxRules.Rate;
    public int TaxC => TaxRules.Rate;
    public int TaxI => TaxRules.Rate;
    /// <summary>Loans of 50,000 taken before they were done away with: they cost interest until paid back.</summary>
    public int Loans;
    public int NegativeDays;
    public bool Bankrupt;
    public readonly List<long> DailyHistory = [];
    public long LastIncome, LastExpense;
    /// <summary>Amusement park tickets sold over the last full day (part of <see cref="LastIncome"/>).</summary>
    public long LastTickets;
    /// <summary>What goods leaving town brought in over the last full day (part of <see cref="LastIncome"/>).</summary>
    public long LastExports;
    /// <summary>What cars at car parks paid over the last full day (part of <see cref="LastIncome"/>).</summary>
    public long LastParking;
    /// <summary>What people from outside who found something to buy brought in over the last full day (part of <see cref="LastIncome"/>).</summary>
    public long LastOutsideTrade;
    /// <summary>What visitors paid at the fair over the last full day (part of <see cref="LastIncome"/>: unlike an event it comes back every week).</summary>
    public long LastFairs;
    /// <summary>What the guests of the night market paid over the last full day, and what the wholesale market was paid for goods that were at the malls in time (parts of <see cref="LastIncome"/>).</summary>
    public long LastNightMarket, LastWholesale;
    /// <summary>What goods that left town by rail brought in over the last full day, and what people who flew in to shop did (parts of <see cref="LastIncome"/>, and none of <see cref="LastExports"/> and <see cref="LastOutsideTrade"/>).</summary>
    public long LastRail, LastAirport;
    /// <summary>What the hours since midnight have already paid in, on account of yesterday's books.</summary>
    public long PaidToday;
    /// <summary>
    /// What events have brought in since midnight, and over the last full day. It is in the purse the moment it is paid and no part of
    /// <see cref="LastIncome"/>: a single good night neither comes in again by the hour nor raises what the city may borrow.
    /// </summary>
    public long EventsToday, LastEvents;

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

    public int Tax(ZoneType z) => z == ZoneType.None ? 0 : TaxRules.Rate;

    public int Tax(IndustryKind k) => TaxRules.Rate;

    /// <summary>What a building pays for the day so far: its people or the staff who came, at its rate; a mall also by how many customers it has.</summary>
    public long TaxOf(in TaxBase b)
    {
        if (b.Zone == ZoneType.Residential)
            return (long)(b.Occupants * TaxRules.PerResident * TaxR * (1 + TaxRules.EducationHomeTax * b.Education));
        var present = Math.Min(b.Arrivals, b.Occupants);
        var rate = b.Industry != IndustryKind.None ? Tax(b.Industry) * b.JobFactor : Tax(b.Zone) * (b.Low ? TaxRules.CornerShopFactor : 1f);
        var campus = b.Campus && TaxRules.OnCampus(b.Industry) ? TaxRules.CampusTax : 1f;
        return (long)(present * TaxRules.PerStaff * rate * (1 + TaxRules.EducationJobTax * b.Education) * b.Trade * campus);
    }

    /// <summary>Somebody has paid at the gate of an event.</summary>
    public void TakeEvent(long amount)
    {
        Money += amount;
        EventsToday += amount;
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
        (LastEvents, EventsToday) = (EventsToday, 0);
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

    /// <summary>Pays back one of the loans an old save still carries; there are no new ones.</summary>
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
        Loans = d.Loans;
        NegativeDays = d.NegativeDays;
        Bankrupt = d.Bankrupt;
        (LastIncome, LastExpense) = (d.LastIncome, d.LastExpense);
        (EventsToday, LastEvents) = (d.EventsToday, d.LastEvents);
        foreach (var bond in d.Bonds ?? [])
            if (bond is [> 0, > 0]) Bonds.Add(new Bond { Daily = bond[0], DaysLeft = (int)bond[1] });
        DailyHistory.AddRange(d.History);
    }
}
