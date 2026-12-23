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

    /// <summary>Seats against pupils for each stage, 0..1.</summary>
    public float ElementaryCover { get; private set; }
    public float HighSchoolCover { get; private set; }
    public float UniversityCover { get; private set; }
    /// <summary>Resident-weighted average education of all homes, 0..1. Holds until the next <see cref="Educate"/>.</summary>
    public float Education { get; set; }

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

    /// <summary>
    /// Parks lift land value around them, fading with distance. Elementary and high schools serve homes within
    /// their radius, the university serves the whole city; each stage counts only as far as its seats cover the
    /// pupils of that age. A school or station without a road does not open.
    /// </summary>
    internal void Survey(int heads)
    {
        Array.Clear(_parkBonus);
        Array.Clear(_parkSecond);
        Array.Clear(_parkNear);
        Array.Clear(_elementaryNear);
        Array.Clear(_highNear);
        Array.Clear(_policeNear);
        Array.Clear(_fireNear);
        Array.Clear(_clinicNear);
        _parks.Clear();
        int seatsE = 0, seatsH = 0, seatsU = 0, police = 0, fire = 0, clinic = 0;
        foreach (var b in _map.Lots())
        {
            switch (b.Kind)
            {
                case var k when CivicSpecs.IsPark(k):
                    Reach.SpreadBestTwo(b.Cell, b.Size, CivicSpecs.ParkRadius(k), CivicSpecs.ParkBonus(k), _parkBonus, _parkSecond);
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.ParkRadius(k), _parkNear);
                    _parks.Add(b.Id);
                    break;
                case BuildingKind.ElementarySchool when b.AccessCell >= 0:
                    seatsE += CivicSpecs.ElementarySeats;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.ElementaryRadius, _elementaryNear);
                    break;
                case BuildingKind.HighSchool when b.AccessCell >= 0:
                    seatsH += CivicSpecs.HighSchoolSeats;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.HighSchoolRadius, _highNear);
                    break;
                case BuildingKind.University when b.AccessCell >= 0: seatsU += CivicSpecs.UniversitySeats; break;
                case BuildingKind.PoliceStation when b.AccessCell >= 0:
                    police += CivicSpecs.PoliceServes;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.ServiceRadius, _policeNear);
                    break;
                case BuildingKind.FireStation when b.AccessCell >= 0:
                    fire += CivicSpecs.FireStationServes;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.ServiceRadius, _fireNear);
                    break;
                case BuildingKind.Clinic when b.AccessCell >= 0:
                    clinic += CivicSpecs.ClinicServes;
                    Reach.Mark(b.Cell, b.Size, CivicSpecs.ServiceRadius, _clinicNear);
                    break;
            }
        }
        for (var i = 0; i < _parkBonus.Length; i++) _parkBonus[i] += _parkSecond[i];
        SurveyLand();
        var pop = Math.Max(1, heads);
        ElementaryCover = Math.Min(1f, seatsE / (pop * CivicSpecs.ElementaryShare));
        HighSchoolCover = Math.Min(1f, seatsH / (pop * CivicSpecs.HighSchoolShare));
        UniversityCover = Math.Min(1f, seatsU / (pop * CivicSpecs.UniversityShare));
        Police = new(_policeNear, Math.Min(1f, police / (float)pop));
        Fire = new(_fireNear, Math.Min(1f, fire / (float)pop));
        Clinic = new(_clinicNear, Math.Min(1f, clinic / (float)pop));
    }

    /// <summary>Every park, service and nuisance around a place counts, so they add up. A service without a road does not open.</summary>
    private void SurveyLand()
    {
        Array.Clear(_placeLift);
        foreach (var b in _map.Lots())
        {
            if (CivicSpecs.IsPark(b.Kind) || CivicSpecs.IsCivic(b.Kind) && b.AccessCell < 0) continue;
            if (CivicSpecs.LandEffect(b.Kind) is (var value, > 0 and var radius)) Reach.Spread(b.Cell, b.Size, radius, value, _placeLift);
        }
        for (var i = 0; i < _placeLift.Length; i++) _placeLift[i] = Math.Clamp(_placeLift[i] + _parkBonus[i], -CivicSpecs.LandSpoilMax, CivicSpecs.LandLiftMax);
    }

    /// <summary>What the schools make of every home, by the last <see cref="Survey"/>.</summary>
    internal void Educate()
    {
        double sum = 0;
        var people = 0;
        foreach (var b in _map.Lots())
        {
            if (b is not { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential }) continue;
            var i = Grid.Index(b.Cell);
            var state = _states[b.Id]!;
            var occupants = _map.Buildings.Occupants(b.Id);
            state.Education = (_elementaryNear[i] ? ElementaryCover * CivicSpecs.ElementaryWeight : 0)
                + (_highNear[i] ? HighSchoolCover * CivicSpecs.HighSchoolWeight : 0)
                + UniversityCover * CivicSpecs.UniversityWeight;
            sum += state.Education * occupants;
            people += occupants;
        }
        Education = people > 0 ? (float)(sum / people) : 0;
    }
}
