namespace OpenCity.Sim;

/// <summary>How much the city wants of each kind of building.</summary>
public sealed partial class SimWorld
{
    private readonly List<int> _commercial = [];

    public int OutsideJobs { get; private set; }

    private void UpdateDemand()
    {
        int pop = 0, employed = 0, unemployed = 0, external = 0, outsideJobs = 0;
        var p = People;
        for (var r = 0; r < p.Capacity; r++)
        {
            if (!p.Alive[r]) continue;
            if (p.Home[r] == Residents.Outside) { external++; continue; }
            pop++;
            if (!p.Worker[r]) continue;
            if (p.Job[r] == Residents.None) unemployed++;
            else employed++;
            if (p.Job[r] == Residents.Outside) outsideJobs++;
        }
        int jobsC = 0, jobsI = 0, filled = 0, customers = 0;
        _commercial.Clear();
        _malls.Clear();
        foreach (var b in Buildings)
        {
            if (b is null || b.Kind != BuildingKind.Zoned || b.Abandoned) continue;
            if (b.Zone == ZoneType.Commercial) 
            {
                jobsC += b.Capacity;
                _commercial.Add(b.Id);
                if (b.IsMall)
                {
                    _malls.Add(b.Id);
                    customers += CommerceSpecs.CustomersNeeded(b.Level);
                }
            }
            if (b.Zone == ZoneType.Industrial) jobsI += b.Capacity;
            if (b.Zone != ZoneType.Residential) filled += b.Occupants;
        }
        Population = pop;
        Employed = employed;
        Unemployed = unemployed;
        ExternalWorkers = external;
        OutsideJobs = outsideJobs;
        Jobs = jobsC + jobsI;
        var vacant = Jobs - filled;
        // people come for jobs (those who commute in from outside would rather live here), shops come for people:
        // only industry grows on its own account
        var outsideLeft = _gates.Count > 0 ? Math.Max(0, IndustrySpecs.OutsideJobs - outsideJobs) : 0;
        DemandR = Math.Clamp((vacant + external + outsideLeft - unemployed) / (60 + pop * 0.15f), -1, 1) - TaxRules.Pressure(Budget.TaxR);
        // shown to the player: shoppers no mall is there for yet
        DemandC = Math.Clamp((pop * CommerceSpecs.ShopperShare - customers) / (30 + pop * 0.1f), -1, 1) - TaxRules.Pressure(Budget.TaxC);
        UpdateIndustryDemand();
        CountFootfall();
    }

    public float Demand(ZoneType z) => z switch
    {
        ZoneType.Residential => DemandR,
        ZoneType.Commercial => DemandC,
        ZoneType.Industrial => DemandI,
        _ => 0,
    };
}
