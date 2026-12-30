namespace OpenCity.Sim;

/// <summary>What people who move in or look for work are told of the ways in and out of the city.</summary>
public sealed partial class SimWorld
{
    /// <summary>The road networks that lead outside.</summary>
    private HashSet<int> LinkedNetworks() => [.. Gates.Select(ComponentOf).Where(LeadsOutside)];

    private void MoveIn()
    {
        _commutes.Forget();
        Life.MoveIn(DemandR, LinkedNetworks());
        KeepHomeCars();
    }

    /// <summary>Goes by the heads counted at the start of the city step, not by those who have moved in or found work since.</summary>
    private void MatchJobs()
    {
        var linked = LinkedNetworks();
        _commutes.Forget();
        Life.FindWork(OutsideJobs, linked);
        Life.SwitchJobs();
        if (ResidentLife.HiresOutside(Unemployed, Population))
            Life.HireOutsiders(OutsiderLimit - ExternalWorkers, linked);
    }
}
