using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class BudgetTests
{
    [Fact]
    public void NobodyCanBorrow_OldLoansCanStillBePaidBack()
    {
        Assert.DoesNotContain(typeof(ISimCommand).Assembly.GetTypes(), t => t.Name == "TakeLoan");
        Assert.Null(typeof(SimWorld).GetMethod("TakeLoan"));
        Assert.DoesNotContain("LoanTaken", Enum.GetNames<SimEvent>());

        var w = SimWorld.CreateNew(1);
        (w.Budget.Money, w.Budget.Loans) = (60_000, 1);
        new RepayLoan().Apply(w);
        Assert.Equal((0, 10_000), (w.Budget.Loans, w.Budget.Money));
    }
}
