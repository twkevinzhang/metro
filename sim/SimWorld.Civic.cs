namespace OpenCity.Sim;

/// <summary>Schools (education), parks (land value) and the police, fire and health services.</summary>
public sealed partial class SimWorld
{
    private readonly float[] _parkBonus = new float[Grid.CellCount];
    private readonly float[] _stationBonus = new float[Grid.CellCount];
    /// <summary>What parks, services and nuisances do to the land, metro stations aside.</summary>
    private readonly float[] _placeLift = new float[Grid.CellCount];
    private readonly bool[] _elementaryNear = new bool[Grid.CellCount];
    private readonly bool[] _highNear = new bool[Grid.CellCount];
    private readonly bool[] _policeNear = new bool[Grid.CellCount];
    private readonly bool[] _fireNear = new bool[Grid.CellCount];
    private readonly bool[] _clinicNear = new bool[Grid.CellCount];

    /// <summary>How far the stations' staff stretches over the whole population, 0..1.</summary>
    public float PoliceCover { get; private set; }
    public float FireCover { get; private set; }
    public float ClinicCover { get; private set; }

    /// <summary>Service reaching a cell, 0 (none) .. 1 (in reach of a station that is not overstretched).</summary>
    public float PoliceAt(Int2 c) => Grid.InBounds(c) && _policeNear[Grid.Index(c)] ? PoliceCover : 0;
    public float FireAt(Int2 c) => Grid.InBounds(c) && _fireNear[Grid.Index(c)] ? FireCover : 0;
    public float ClinicAt(Int2 c) => Grid.InBounds(c) && _clinicNear[Grid.Index(c)] ? ClinicCover : 0;

    /// <summary>Whether the city is big enough to miss its police, fire brigade and clinics.</summary>
    public bool NeedsServices => Population >= Specs.ServicesFromPopulation;

    /// <summary>Land value a building loses to crime, fire risk and (homes only) poor health.</summary>
    public float ServiceGap(Building b)
    {
        if (!NeedsServices) return 0;
        var gap = b.Crime * Specs.CrimeLandValue + b.FireRisk * Specs.FireLandValue;
        if (b.Zone == ZoneType.Residential) gap += (1 - b.Health) * Specs.HealthLandValue;
        return gap;
    }

    /// <summary>Seats against pupils for each stage, 0..1.</summary>
    public float ElementaryCover { get; private set; }
    public float HighSchoolCover { get; private set; }
    public float UniversityCover { get; private set; }
    /// <summary>Resident-weighted average education of all homes, 0..1.</summary>
    public float Education { get; internal set; }

    public float ParkBonusAt(Int2 c) => Grid.InBounds(c) ? _parkBonus[Grid.Index(c)] : 0;

    /// <summary>Land value a cell gets from the metro stations around it.</summary>
    public float StationBonusAt(Int2 c) => Grid.InBounds(c) ? _stationBonus[Grid.Index(c)] : 0;

    /// <summary>What everything around a cell adds to its land value, or takes off it: water in view, parks, services, plants and dumps, and metro stations.</summary>
    public float LandLiftAt(Int2 c) => Grid.InBounds(c) ? LandLift(Grid.Index(c)) : 0;

    private float LandLift(int cell) => (_waterView[cell] ? WaterViewBonus : 0) + _placeLift[cell] + _stationBonus[cell];

    /// <summary>The surroundings changed: every standing building is worth more or less at once.</summary>
    private void RevalueLand()
    {
        foreach (var b in Buildings)
            if (b is { Kind: BuildingKind.Zoned }) Revalue(b);
    }

    private void Revalue(Building b) => b.LandValue = Math.Min(MeritOf(b), LandCeiling(b.Zone, Grid.Index(b.Cell)));

    /// <summary>What the land under a building would be worth with every shop it needs.</summary>
    private float MeritOf(Building b) => Math.Clamp(b.OwnValue + LandLift(Grid.Index(b.Cell)), 0.1f, 1f);

    /// <summary>Every park, service and nuisance around a place counts, so they add up. A service without a road does not open.</summary>
    private void RecomputePlaceLift()
    {
        Array.Clear(_placeLift);
        foreach (var b in Buildings)
        {
            if (b is null || IsCivic(b.Kind) && !Specs.IsPark(b.Kind) && b.AccessCell < 0) continue;
            if (Specs.LandEffect(b.Kind) is (var value, > 0 and var radius)) Spread(b, radius, value, _placeLift);
        }
        for (var i = 0; i < _placeLift.Length; i++) _placeLift[i] = Math.Clamp(_placeLift[i], -Specs.LandSpoilMax, Specs.LandLiftMax);
    }

    public bool ElementaryNear(Int2 c) => Grid.InBounds(c) && _elementaryNear[Grid.Index(c)];
    public bool HighSchoolNear(Int2 c) => Grid.InBounds(c) && _highNear[Grid.Index(c)];

    private static bool IsCivic(BuildingKind k) => k >= BuildingKind.ElementarySchool;

    /// <summary>
    /// Parks lift land value around them, fading with distance. Elementary and high schools serve homes within
    /// their radius, the university serves the whole city; each stage counts only as far as its seats cover the
    /// pupils of that age. A school without a road does not open.
    /// </summary>
    public void RecomputeCivic()
    {
        Array.Clear(_parkBonus);
        RecomputeStationBonus();
        Array.Clear(_elementaryNear);
        Array.Clear(_highNear);
        Array.Clear(_policeNear);
        Array.Clear(_fireNear);
        Array.Clear(_clinicNear);
        _parks.Clear();
        int seatsE = 0, seatsH = 0, seatsU = 0, police = 0, fire = 0, clinic = 0;
        foreach (var b in Buildings)
        {
            if (b is null) continue;
            switch (b.Kind)
            {
                case var k when Specs.IsPark(k):
                    Spread(b, Specs.ParkRadius(k), Specs.ParkBonus(k), _parkBonus);
                    _parks.Add(b.Id);
                    break;
                case BuildingKind.ElementarySchool when b.AccessCell >= 0:
                    seatsE += Specs.ElementarySeats;
                    Mark(b, Specs.ElementaryRadius, _elementaryNear);
                    break;
                case BuildingKind.HighSchool when b.AccessCell >= 0:
                    seatsH += Specs.HighSchoolSeats;
                    Mark(b, Specs.HighSchoolRadius, _highNear);
                    break;
                case BuildingKind.University when b.AccessCell >= 0: seatsU += Specs.UniversitySeats; break;
                case BuildingKind.PoliceStation when b.AccessCell >= 0:
                    police += Specs.PoliceServes;
                    Mark(b, Specs.ServiceRadius, _policeNear);
                    break;
                case BuildingKind.FireStation when b.AccessCell >= 0:
                    fire += Specs.FireStationServes;
                    Mark(b, Specs.ServiceRadius, _fireNear);
                    break;
                case BuildingKind.Clinic when b.AccessCell >= 0:
                    clinic += Specs.ClinicServes;
                    Mark(b, Specs.ServiceRadius, _clinicNear);
                    break;
            }
        }
        RecomputePlaceLift();
        CoverHomes();
        RevalueLand();
        var pop = Math.Max(1, People.AliveCount);
        ElementaryCover = Math.Min(1f, seatsE / (pop * Specs.ElementaryShare));
        HighSchoolCover = Math.Min(1f, seatsH / (pop * Specs.HighSchoolShare));
        UniversityCover = Math.Min(1f, seatsU / (pop * Specs.UniversityShare));
        PoliceCover = Math.Min(1f, police / (float)pop);
        FireCover = Math.Min(1f, fire / (float)pop);
        ClinicCover = Math.Min(1f, clinic / (float)pop);

        double sum = 0;
        var people = 0;
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential }) continue;
            var i = Grid.Index(b.Cell);
            b.Education = (_elementaryNear[i] ? ElementaryCover * Specs.ElementaryWeight : 0)
                + (_highNear[i] ? HighSchoolCover * Specs.HighSchoolWeight : 0)
                + UniversityCover * Specs.UniversityWeight;
            sum += b.Education * b.Occupants;
            people += b.Occupants;
        }
        Education = people > 0 ? (float)(sum / people) : 0;
        RecomputeCrime();
        RecomputeEmergency();
    }

    private static void Spread(Building park, int radius, float bonus, float[] into)
    {
        var mid = park.Size / 2f - 0.5f;
        var reach = radius + park.Size / 2f;
        for (var dy = -radius; dy < park.Size + radius; dy++)
        for (var dx = -radius; dx < park.Size + radius; dx++)
        {
            var c = new Int2(park.Cell.X + dx, park.Cell.Y + dy);
            if (!Grid.InBounds(c)) continue;
            var d = MathF.Sqrt((dx - mid) * (dx - mid) + (dy - mid) * (dy - mid));
            if (d > reach) continue;
            into[Grid.Index(c)] += bonus * (1 - 0.6f * d / reach);
        }
    }

    /// <summary>Whether a cell lies within <paramref name="radius"/> of a lot, the way <see cref="Mark"/> counts it.</summary>
    private static bool InReach(Building lot, Int2 c, int radius)
    {
        var mid = lot.Size / 2f - 0.5f;
        float dx = c.X - lot.Cell.X - mid, dy = c.Y - lot.Cell.Y - mid;
        return dx >= -radius - mid && dy >= -radius - mid && dx <= radius + mid && dy <= radius + mid
            && dx * dx + dy * dy <= (radius + 1) * (radius + 1);
    }

    private static void Mark(Building school, int radius, bool[] near)
    {
        var mid = school.Size / 2f - 0.5f;
        for (var dy = -radius; dy < school.Size + radius; dy++)
        for (var dx = -radius; dx < school.Size + radius; dx++)
        {
            var c = new Int2(school.Cell.X + dx, school.Cell.Y + dy);
            if (!Grid.InBounds(c)) continue;
            if ((dx - mid) * (dx - mid) + (dy - mid) * (dy - mid) <= (radius + 1) * (radius + 1)) near[Grid.Index(c)] = true;
        }
    }
}
