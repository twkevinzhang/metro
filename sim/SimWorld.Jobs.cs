namespace OpenCity.Sim;

/// <summary>What people who move in or look for work are told of the ways in and out of the city.</summary>
public sealed partial class SimWorld
{
    /// <summary>The road networks that lead outside.</summary>
    private HashSet<int> LinkedNetworks() => [.. Gates.Select(ComponentOf).Where(LeadsOutside)];

    private void MoveIn() => Life.MoveIn(DemandR, LinkedNetworks());

    /// <summary>Goes by the heads counted at the start of the city step, not by those who have moved in or found work since.</summary>
    private void MatchJobs()
    {
        var linked = LinkedNetworks();
        _commutes.Forget();
        Life.FindWork(OutsideJobs, linked);
        Life.SwitchJobs();
        if (ResidentLife.HiresOutside(Unemployed, Population))
            Life.HireOutsiders(OutsiderLimit - ExternalWorkers, linked, StationsFromOutside(), MetroNetwork.WalkRadiusCells);
    }

    /// <summary>For each line from outside, where the stations stand that can be reached from its portal.</summary>
    private List<Int2[]> StationsFromOutside() =>
        [.. Metro.Lines.Select(Transit.Metro.PortalOf).Where(portal => portal >= 0).Select(Transit.Metro.ReachedFrom)];
}
