namespace OpenCity.Sim;

/// <summary>Public services: what they are told of the city, and what they want done in it.</summary>
public sealed partial class SimWorld
{
    private readonly CivicServices _civic;
    private Conditions[] _conditions = [];
    private int[] _unschooled = [];
    private float[] _homeEducation = [];

    private CivicServices NewCivicServices() => new(View, new StateView<CivicState>(Buildings, b => b.CivicState), BuildingAt, Roads, _components, Traffic.EmergencyPaths, Clock,
        // streams of their own, so crimes and park trips do not reshuffle fires, nor any of them how the city grows
        streets: new Random(Seed * 31 + 7), emergencies: new Random(Seed * 31 + 11), Carry, new VisitorParking(VisitorComes, VisitorLeaves));

    private void Carry(ServiceOrder order)
    {
        switch (order)
        {
            case ServiceOrder.Go go: Dispatch(go.Trip); break;
            case ServiceOrder.Recall recall: Recall(recall.Owners); break;
            case ServiceOrder.BurnedDown burned: Demolish(burned.Building); break;
        }
    }

    /// <summary>Takes vehicles off the road wherever they are; nobody hears of their trips again.</summary>
    private void Recall(IReadOnlySet<TripOwner> owners) => Traffic.Recall(owners);

    private Headcount HeadsNow => new(Population, People.AliveCount + _shoppersFromOutside, Employed, Unemployed, Unschooled);

    private int _shoppersFromOutside;
    /// <summary>People without schooling: residents who never finished elementary school, and everybody from off the map who works here or came to shop yesterday. As of the last time the services were looked over.</summary>
    public int Unschooled { get; private set; }
    /// <summary>Those of them who are from off the map, and never will be schooled.</summary>
    public int UnschooledFromOutside { get; private set; }

    /// <summary>Everybody counts once: residents at home, the others where they work or shopped.</summary>
    private void CountUnschooled()
    {
        if (_unschooled.Length < Buildings.Count) _unschooled = new int[Buildings.Count * 2];
        Array.Clear(_unschooled);
        int all = 0, outside = 0;
        for (var p = 0; p < People.Capacity; p++)
        {
            if (!People.Alive[p] || People.Schooled[p] != Schooling.None) continue;
            all++;
            var from = People.Home[p] == Residents.Outside;
            if (from) outside++;
            if ((from ? People.Job[p] : People.Home[p]) is >= 0 and var at) _unschooled[at]++;
        }
        _shoppersFromOutside = 0;
        foreach (var b in Buildings)
        {
            if (b is not { IsMall: true, Abandoned: false }) continue;
            // whoever works here is counted there
            var came = b.MallState.OutsideByYesterday.Sum() - b.MallState.AfterWorkYesterday;
            _unschooled[b.Id] += came;
            _shoppersFromOutside += came;
        }
        (Unschooled, UnschooledFromOutside) = (all + _shoppersFromOutside, outside + _shoppersFromOutside);
    }

    /// <summary>How many people without schooling are at a building, as of the last time the services were looked over. They bring crime, fires and calls for an ambulance.</summary>
    public int UnschooledAt(Building b) => b.Id < _unschooled.Length ? _unschooled[b.Id] : 0;

    private ReadOnlySpan<Conditions> ConditionsNow()
    {
        if (_conditions.Length < Buildings.Count) _conditions = new Conditions[Buildings.Count * 2];
        CountUnschooled();
        for (var i = 0; i < Buildings.Count; i++)
            _conditions[i] = Buildings[i] is { } b ? new(b.TrashPile, b.Watered, b.Sewered, IndustrySpecs.Pollution(b.Industry), b.Abandoned ? 0 : _unschooled[i]) : default;
        return _conditions.AsSpan(0, Buildings.Count);
    }

    /// <summary>How far the stations' staff stretches over the whole population, 0..1.</summary>
    public float PoliceCover => _civic.Coverage.Police.Cover;
    public float FireCover => _civic.Coverage.Fire.Cover;
    public float ClinicCover => _civic.Coverage.Clinic.Cover;

    /// <summary>Service reaching a cell, 0 (none) .. 1 (in reach of a station that is not overstretched).</summary>
    public float PoliceAt(Int2 c) => _civic.Coverage.Police.At(c);
    public float FireAt(Int2 c) => _civic.Coverage.Fire.At(c);
    public float ClinicAt(Int2 c) => _civic.Coverage.Clinic.At(c);

    /// <summary>Whether the city is big enough to miss its police, fire brigade and clinics.</summary>
    public bool NeedsServices => CivicServices.IsTown(Population);

    /// <summary>The seats and the reach of the schools as the residents are told of them.</summary>
    public Schools SchoolsNow => new(_civic.Coverage.ElementarySeats, _civic.Coverage.HighSchoolSeats, _civic.Coverage.UniversitySeats, _civic.Coverage.ElementaryReach, _civic.Coverage.HighSchoolReach);
    /// <summary>Seats of a stage in the whole city.</summary>
    public int SchoolSeats(Schooling stage) => SchoolsNow.Seats(stage);
    /// <summary>A stage of school in the whole city, as it stands this moment.</summary>
    public SchoolCount SchoolCount(Schooling stage) => Life.CountSchool(stage, SchoolsNow);
    /// <summary>Resident-weighted average education of all homes, 0..1.</summary>
    public float Education => _civic.Coverage.Education;

    public bool ElementaryNear(Int2 c) => _civic.Coverage.ElementaryNear(c);
    public bool HighSchoolNear(Int2 c) => _civic.Coverage.HighSchoolNear(c);
    /// <summary>Whether a building stands within reach of a university; what that is worth depends on its kind.</summary>
    public bool CampusNear(Building b) => _civic.Coverage.CampusNear(b.Cell, b.Size);
    public bool CampusAt(Int2 c) => _civic.Coverage.CampusNear(c, 1);

    public float ParkBonusAt(Int2 c) => Grid.InBounds(c) ? _civic.Coverage.ParkBonus[Grid.Index(c)] : 0;

    private static bool IsCivic(BuildingKind k) => CivicSpecs.IsCivic(k);

    /// <summary>Looks all public services over: where they reach, and what they make of life in every building.</summary>
    public void RecomputeCivic()
    {
        CountUnschooled();
        _civic.Survey(HeadsNow);
        CoverHomes();
        Life.HomeSchooling(ref _homeEducation);
        _civic.Assess(HeadsNow, ConditionsNow(), _homeEducation);
        UpdateSickLeave();
    }

    private void UpdateSickLeave()
    {
        foreach (var b in Buildings)
            if (b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential }) b.StaffState.SickShare = NeedsServices ? CivicServices.SickLeave(b.CivicState) : 0;
    }

    /// <summary>Share of the people a service fails: those it does not get to, and of the others as many as its staff is too few for. Schools have their seats counted elsewhere.</summary>
    public float Unserved(BuildingKind service) => LeftOut(service) is var left && NeedsServices && Serves(service) > 0 ? 1 - (1 - left) * CoverOf(service) : left;

    /// <summary>How many more stations it takes before their staff goes round; 0 when it does.</summary>
    public int StationsShort(BuildingKind service) => !NeedsServices || Serves(service) is not (> 0 and var each) ? 0
        : Math.Max(0, (HeadsNow.Load + each - 1) / each - Buildings.Count(b => b is { AccessCell: >= 0 } && b.Kind == service));

    /// <summary>How many people the services have to look after, those without schooling counted <see cref="CivicSpecs.UnschooledCountAs"/> times.</summary>
    public int ServiceLoad => HeadsNow.Load;

    private float CoverOf(BuildingKind service) => service switch { BuildingKind.PoliceStation => PoliceCover, BuildingKind.FireStation => FireCover, _ => ClinicCover };
    private static int Serves(BuildingKind service) => service switch { BuildingKind.PoliceStation => CivicSpecs.PoliceServes, BuildingKind.FireStation => CivicSpecs.FireStationServes, BuildingKind.Clinic => CivicSpecs.ClinicServes, _ => 0 };

    /// <summary>Share of the people in the city that a service does not get to; 0 while the city is too small to miss it. Police and fire brigade are there for staff as well as residents.</summary>
    public float LeftOut(BuildingKind service)
    {
        if (Population < (service == BuildingKind.ElementarySchool ? CivicSpecs.SchoolsFromPopulation : CivicSpecs.ServicesFromPopulation)) return 0;
        var homesOnly = service is BuildingKind.ElementarySchool or BuildingKind.Clinic;
        int all = 0, without = 0;
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned } || homesOnly && b.Zone != ZoneType.Residential) continue;
            all += b.Occupants;
            var reached = service switch
            {
                BuildingKind.PoliceStation => PoliceAt(b.Cell) > 0,
                BuildingKind.FireStation => FireAt(b.Cell) > 0,
                BuildingKind.Clinic => ClinicAt(b.Cell) > 0,
                _ => ElementaryNear(b.Cell),
            };
            if (!reached) without += b.Occupants;
        }
        return all > 0 ? without / (float)all : 0;
    }
}
