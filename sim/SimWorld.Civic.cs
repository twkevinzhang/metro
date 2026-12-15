namespace OpenCity.Sim;

/// <summary>Schools (education) and parks (land value).</summary>
public sealed partial class SimWorld
{
    private readonly float[] _parkBonus = new float[Grid.CellCount];
    private readonly bool[] _elementaryNear = new bool[Grid.CellCount];
    private readonly bool[] _highNear = new bool[Grid.CellCount];

    /// <summary>Seats against pupils for each stage, 0..1.</summary>
    public float ElementaryCover { get; private set; }
    public float HighSchoolCover { get; private set; }
    public float UniversityCover { get; private set; }
    /// <summary>Resident-weighted average education of all homes, 0..1.</summary>
    public float Education { get; private set; }

    public float ParkBonusAt(Int2 c) => Grid.InBounds(c) ? _parkBonus[Grid.Index(c)] : 0;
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
        Array.Clear(_elementaryNear);
        Array.Clear(_highNear);
        int seatsE = 0, seatsH = 0, seatsU = 0;
        foreach (var b in Buildings)
        {
            if (b is null) continue;
            switch (b.Kind)
            {
                case BuildingKind.SmallPark: Spread(b, Specs.SmallParkRadius, Specs.SmallParkBonus); break;
                case BuildingKind.LargePark: Spread(b, Specs.LargeParkRadius, Specs.LargeParkBonus); break;
                case BuildingKind.ElementarySchool when b.AccessCell >= 0:
                    seatsE += Specs.ElementarySeats;
                    Mark(b, Specs.ElementaryRadius, _elementaryNear);
                    break;
                case BuildingKind.HighSchool when b.AccessCell >= 0:
                    seatsH += Specs.HighSchoolSeats;
                    Mark(b, Specs.HighSchoolRadius, _highNear);
                    break;
                case BuildingKind.University when b.AccessCell >= 0: seatsU += Specs.UniversitySeats; break;
            }
        }
        var pop = Math.Max(1, People.AliveCount);
        ElementaryCover = Math.Min(1f, seatsE / (pop * Specs.ElementaryShare));
        HighSchoolCover = Math.Min(1f, seatsH / (pop * Specs.HighSchoolShare));
        UniversityCover = Math.Min(1f, seatsU / (pop * Specs.UniversityShare));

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
    }

    private void Spread(Building park, int radius, float bonus)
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
            var v = bonus * (1 - 0.6f * d / reach);
            var i = Grid.Index(c);
            if (v > _parkBonus[i]) _parkBonus[i] = v;
        }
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
