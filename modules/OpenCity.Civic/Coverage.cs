namespace OpenCity.Sim;

/// <summary>What schools, parks and stations do for the places around them, and how far their seats and staff go.</summary>
public sealed class Coverage
{
    private readonly CityMap _map;
    private readonly IReadOnlyList<CivicState?> _states;
    private readonly float[] _parkBonus = new float[Grid.CellCount], _parkSecond = new float[Grid.CellCount];
    private readonly bool[] _parkNear = new bool[Grid.CellCount];
    private readonly float[] _placeLift = new float[Grid.CellCount];
    private readonly bool[] _elementaryNear = new bool[Grid.CellCount];
    private readonly bool[] _highNear = new bool[Grid.CellCount];
    private readonly bool[] _campusNear = new bool[Grid.CellCount];
    private readonly bool[] _policeNear = new bool[Grid.CellCount];
    private readonly bool[] _fireNear = new bool[Grid.CellCount];
    private readonly bool[] _clinicNear = new bool[Grid.CellCount];
    private readonly List<int> _parks = [];

    internal Coverage(CityMap map, IReadOnlyList<CivicState?> states)
    {
        _map = map;
        _states = states;
        Police = new(_policeNear, 0);
        Fire = new(_fireNear, 0);
        Clinic = new(_clinicNear, 0);
    }

    public ServiceReach Police { get; private set; }
    public ServiceReach Fire { get; private set; }
    public ServiceReach Clinic { get; private set; }

    /// <summary>Seats of each stage in the whole city, in schools that have a road.</summary>
    public int ElementarySeats { get; private set; }
    public int HighSchoolSeats { get; private set; }
    public int UniversitySeats { get; private set; }
    /// <summary>By cell: whether a school of the stage that has a road reaches it. A university reaches everywhere.</summary>
    public bool[] ElementaryReach => _elementaryNear;
    public bool[] HighSchoolReach => _highNear;
    /// <summary>Resident-weighted average education of all homes, 0..1. Holds until the next <see cref="Educate"/>.</summary>
    public float Education { get; private set; }

    /// <summary>All parks, as of the last <see cref="Survey"/>.</summary>
    public IReadOnlyList<int> Parks => _parks;
    /// <summary>By cell: what the parks around add to the land. Only the best two of them count.</summary>
    public ReadOnlySpan<float> ParkBonus => _parkBonus;
    /// <summary>By cell: what parks, services and nuisances around do to the land.</summary>
    public ReadOnlySpan<float> PlaceLift => _placeLift;

    /// <summary>Whether a cell lies within reach of any park: people who live there walk to it.</summary>
    public bool ParkNear(Int2 c) => Grid.InBounds(c) && _parkNear[Grid.Index(c)];
    public bool ElementaryNear(Int2 c) => Grid.InBounds(c) && _elementaryNear[Grid.Index(c)];
    public bool HighSchoolNear(Int2 c) => Grid.InBounds(c) && _highNear[Grid.Index(c)];

    /// <summary>Whether any cell of a lot lies within <see cref="CivicSpecs.CampusRadius"/> of a university that has a road.</summary>
    public bool CampusNear(Int2 lot, int size)
    {
        for (var dy = 0; dy < size; dy++)
        for (var dx = 0; dx < size; dx++)
            if (new Int2(lot.X + dx, lot.Y + dy) is var c && Grid.InBounds(c) && _campusNear[Grid.Index(c)]) return true;
        return false;
    }

    /// <summary>
    /// Parks lift land value around them, fading with distance. Elementary and high schools serve homes within
    /// their radius, the university serves the whole city; the seats of a stage are counted for the city as a
    /// whole. A school or station without a road, power and water does not open, nor does a park without the last two.
    /// </summary>
    /// <param name="load">See <see cref="Headcount.Load"/>.</param>
    internal void Survey(int load)
    {
        Array.Clear(_parkBonus);
        Array.Clear(_parkSecond);
        Array.Clear(_parkNear);
        Array.Clear(_elementaryNear);
        Array.Clear(_highNear);
        Array.Clear(_campusNear);
        Array.Clear(_policeNear);
        Array.Clear(_fireNear);
        Array.Clear(_clinicNear);
        _parks.Clear();
        int seatsE = 0, seatsH = 0, seatsU = 0, police = 0, fire = 0, clinic = 0;
        foreach (var b in _map.Lots())
        {
            switch (b.Kind)
            {
                case var k when CivicSpecs.IsPark(k) && _map.Buildings.HasUtilities(b.Id):
                    Reach.SpreadBestTwo(b.Cell, b.Size, CivicSpecs.ParkRadius(k), CivicSpecs.ParkBonus(k), _parkBonus, _parkSecond);
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.ParkRadius(k), _parkNear);
                    _parks.Add(b.Id);
                    break;
                case BuildingKind.ElementarySchool when _map.Open(b):
                    seatsE += CivicSpecs.ElementarySeats;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.ElementaryRadius, _elementaryNear);
                    break;
                case BuildingKind.HighSchool when _map.Open(b):
                    seatsH += CivicSpecs.HighSchoolSeats;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.HighSchoolRadius, _highNear);
                    break;
                case BuildingKind.University when _map.Open(b):
                    seatsU += CivicSpecs.UniversitySeats;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.CampusRadius, _campusNear);
                    break;
                case BuildingKind.PoliceStation when _map.Open(b):
                    police += CivicSpecs.PoliceServes;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.ServiceRadius, _policeNear);
                    break;
                case BuildingKind.FireStation when _map.Open(b):
                    fire += CivicSpecs.FireStationServes;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.ServiceRadius, _fireNear);
                    break;
                case BuildingKind.Clinic when _map.Open(b):
                    clinic += CivicSpecs.ClinicServes;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.ServiceRadius, _clinicNear);
                    break;
            }
        }
        for (var i = 0; i < _parkBonus.Length; i++) _parkBonus[i] += _parkSecond[i];
        SurveyLand();
        var pop = Math.Max(1, load);
        (ElementarySeats, HighSchoolSeats, UniversitySeats) = (seatsE, seatsH, seatsU);
        Police = new(_policeNear, Math.Min(1f, police / (float)pop));
        Fire = new(_fireNear, Math.Min(1f, fire / (float)pop));
        Clinic = new(_clinicNear, Math.Min(1f, clinic / (float)pop));
    }

    /// <summary>Every park, service and nuisance around a place counts, so they add up. A service without a road, power and water does not open, nor does a car park no car gets into.</summary>
    private void SurveyLand()
    {
        Array.Clear(_placeLift);
        foreach (var b in _map.Lots())
        {
            if (CivicSpecs.IsPark(b.Kind) || (b.Kind is BuildingKind.CarPark or BuildingKind.ParkingGarage ? b.AccessCell < 0 : CivicSpecs.IsCivic(b.Kind) && !_map.Open(b))) continue;
            if (CivicSpecs.LandEffect(b.Kind) is (var value, > 0 and var radius)) Reach.Spread(b.Cell, b.Size, radius, value, _placeLift);
        }
        for (var i = 0; i < _placeLift.Length; i++) _placeLift[i] = Math.Clamp(_placeLift[i] + _parkBonus[i], -CivicSpecs.LandSpoilMax, CivicSpecs.LandLiftMax);
    }

    /// <summary>Takes down how schooled the people of every home are.</summary>
    /// <param name="homeEducation">By building number, 0..1.</param>
    internal void Educate(ReadOnlySpan<float> homeEducation)
    {
        double sum = 0;
        var people = 0;
        foreach (var b in _map.Lots())
        {
            if (b is not { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential }) continue;
            var state = _states[b.Id]!;
            var occupants = _map.Buildings.Occupants(b.Id);
            state.Education = b.Id < homeEducation.Length ? homeEducation[b.Id] : 0;
            sum += state.Education * occupants;
            people += occupants;
        }
        Education = people > 0 ? (float)(sum / people) : 0;
    }
}
