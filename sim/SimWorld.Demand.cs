namespace OpenCity.Sim;

/// <summary>How much the city wants of each kind of building.</summary>
public sealed partial class SimWorld
{
    private readonly List<int> _commercial = [];

    public int OutsideJobs { get; private set; }
    /// <summary>The work that <see cref="DemandR"/> goes by.</summary>
    internal JobMarket WorkToBeHad { get; private set; }

    private void UpdateDemand()
    {
        var (pop, employed, unemployed, external, outsideJobs) = Life.Count();
        int jobsC = 0, jobsI = 0, vacant = 0, customers = 0;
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
            // whoever moves in has yet to go to school, and could not take the others
            if (b.Zone != ZoneType.Residential && Shared.SchoolingNeeded(b.Industry) == Schooling.None) vacant += b.Capacity - b.Occupants;
        }
        Population = pop;
        Employed = employed;
        Unemployed = unemployed;
        ExternalWorkers = external;
        OutsideJobs = outsideJobs;
        Jobs = jobsC + jobsI;
        // people come for jobs (those who commute in from outside would rather live here), shops come for people:
        // only industry grows on its own account
        var outsideLeft = Gates.Count > 0 ? Math.Max(0, IndustrySpecs.OutsideJobs - outsideJobs) : 0;
        WorkToBeHad = new(vacant, external, outsideLeft, unemployed, pop);
        DemandR = HomeDemand.Of(WorkToBeHad);
        DemandC = Malls.Demand(pop, customers);
        UpdateIndustryDemand();
        _wants.Homes(WorkToBeHad);
        _wants.Malls(pop, customers);
        foreach (var k in FirmSpecs.All) _wants.Industry(k, _industryDemand.FactorsOf(k));
        CountFootfall();
    }

    /// <summary>Corner shops are wanted by those who have none nearby, not even one that is yet to open. Goes by the reach found last.</summary>
    private void CountCornerDemand()
    {
        int housed = 0, unserved = 0;
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false }) continue;
            housed += b.Occupants;
            if (!ShopPlanned(b.Cell)) unserved += b.Occupants;
        }
        DemandCorner = housed > 0 ? unserved / (float)housed : 0;
        _wants.Shops(unserved, housed);
    }

    public float Demand(ZoneType z) => z switch
    {
        ZoneType.Residential => DemandR,
        ZoneType.Commercial => DemandC,
        ZoneType.Industrial => DemandI,
        _ => 0,
    };
}
