namespace OpenCity.Sim;

/// <summary>
/// The landmark a city gets once it earns enough: the central park or the convention center, never both. What is chosen stays:
/// it cannot be torn down, built over or taken back, only moved.
/// </summary>
public sealed partial class SimWorld
{
    /// <summary>The stage of <see cref="Milestones"/> that opens the choice.</summary>
    private const int SignatureStage = 1;

    /// <summary>The landmark that was chosen at a stage, or null.</summary>
    public Building? LandmarkOf(int stage) => Buildings.Find(b => b is not null && Specs.StageOf(b.Kind) == stage);

    /// <summary>The park or the hall that was chosen, or null.</summary>
    public Building? Signature => LandmarkOf(SignatureStage);

    /// <summary>Whether the city has earned the park or the hall and is yet to choose which.</summary>
    public bool MayChooseSignature => MayChoose(SignatureStage);

    /// <summary>How many of the choices that are for good have been made.</summary>
    private int ChoicesMade => Enumerable.Range(0, Milestones.Reached.Length).Count(stage => Chosen(stage) >= 0);

    /// <summary>The central park while midnight goes through the homes, as long as it is open.</summary>
    private Building? _parkTonight;

    /// <summary>Whether a home stands close enough to the central park to be happier for it.</summary>
    private static bool LivesBeside(Building park, Building home) => CivicSpecs.ParkCovers(BuildingKind.CentralPark, park.Cell, park.Size, home.Cell);

    /// <summary>Whether a home is happier for the central park next to it, as things stand.</summary>
    public bool LivesByCentralPark(Building home) =>
        home.Zone == ZoneType.Residential && Signature is { Kind: BuildingKind.CentralPark, HasUtilities: true } park && LivesBeside(park, home);

    /// <summary>The apartments one level short of the last that a central park would make happy enough to get there, and that nothing else does.</summary>
    /// <param name="lot">Where it would stand.</param>
    public List<Building> LiftedByPark(Int2 lot) =>
        [.. Buildings.Where(b => b is not null && CivicSpecs.ParkCovers(BuildingKind.CentralPark, lot, Specs.Size(BuildingKind.CentralPark), b.Cell) && WantsPark(b)).Select(b => b!)];

    /// <summary>Whether it is a central park next to it that an apartment building lacks to be happy enough for the last level.</summary>
    private bool WantsPark(Building b) => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false, Level: LandSpecs.MaxLevel - 1, Happiness.Value: >= 0 }
        && _bustle.Around(Grid.Index(b.Cell)) < Tuning.BustleNeeded
        && !HappyWithout(b) && Happiness.Grows(Math.Min(1, HappinessWithout(b) + Happiness.FromCentralPark), Tuning.HappyEnough);

    /// <summary>The most apartments a central park could lift anywhere it can be built now.</summary>
    public int MostLiftedByPark()
    {
        var (size, reach) = (Specs.Size(BuildingKind.CentralPark), CivicSpecs.CentralParkRadius);
        var lifted = new int[Grid.CellCount];
        foreach (var b in Buildings)
        {
            if (b is null || !WantsPark(b)) continue;
            for (var y = b.Cell.Y - reach - size + 1; y <= b.Cell.Y + reach; y++)
            for (var x = b.Cell.X - reach - size + 1; x <= b.Cell.X + reach; x++)
                if (Grid.InBounds(new Int2(x, y)) && CivicSpecs.ParkCovers(BuildingKind.CentralPark, new(x, y), size, b.Cell)) lifted[Grid.Index(x, y)]++;
        }
        return Enumerable.Range(0, Grid.CellCount).Where(i => lifted[i] > 0).OrderByDescending(i => lifted[i]).Where(i => CanPlace(Grid.FromIndex(i), BuildingKind.CentralPark)).Select(i => lifted[i]).FirstOrDefault();
    }

    /// <summary>The most people a fair could draw at the places nearest to the ways into the city.</summary>
    public int MostFairVisitors()
    {
        const int looks = 8, apart = 6;
        int FromGate(Int2 c) => Gates.Count == 0 ? 0 : Gates.Min(g => Grid.FromIndex(g) is var at ? Math.Abs(at.X - c.X) + Math.Abs(at.Y - c.Y) : 0);
        var best = 0;
        List<Int2> seen = [];
        foreach (var lot in Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex).Where(c => CanPlace(c, BuildingKind.ConventionCenter)).OrderBy(FromGate))
        {
            if (seen.Exists(s => Math.Abs(s.X - lot.X) + Math.Abs(s.Y - lot.Y) < apart)) continue;
            best = Math.Max(best, FairVisitors(FairMinutesAt(lot)));
            seen.Add(lot);
            if (best == EventSpecs.FairAudience || seen.Count == looks) break;
        }
        return best;
    }

    /// <summary>How happy a home would be without the central park that stands now.</summary>
    private float HappinessWithout(Building b) => LivesByCentralPark(b) ? Happiness.Of(b.Happiness.Day) : b.Happiness.Value;

    private bool HappyWithout(Building b) => Happiness.Grows(HappinessWithout(b), Tuning.HappyEnough);

    /// <summary>For tests: closes the day of one home as midnight does, with the park open or shut.</summary>
    internal void CloseHappinessForTests(Building home, bool open)
    {
        _parkTonight = open ? Signature : null;
        (home.Health, home.CivicState.Leisure) = (0.5f, 0.5f);
        Life.ShareAtWork(ref _atWork);
        CloseHappiness(home);
    }

    /// <summary>Apartments at the last level next to the central park.</summary>
    public int TowersByCentralPark => Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Abandoned: false, Level: LandSpecs.MaxLevel } && LivesByCentralPark(b));
}
