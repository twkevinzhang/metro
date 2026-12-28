using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

/// <summary>What is said to make way for a thing in hand is what is gone once it is built.</summary>
public class DisplacedTests
{
    private const int Y = 40;

    /// <summary>A street with homes, shops and firms on both sides of it, two rows deep.</summary>
    private static SimWorld Town()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 10_000_000;
        Assert.True(w.PlaceRoad(new(30, Y), new(60, Y), 4));
        for (var x = 30; x <= 60; x++)
        for (var row = 1; row <= 2; row++)
        {
            MallTown.Grow(w, new(x, Y - row), x % 2 == 0 ? ZoneType.Residential : ZoneType.Commercial, 1);
            MallTown.GrowIndustry(w, new(x, Y + row), x % 2 == 0 ? IndustryKind.Manufacturing : IndustryKind.Headquarters, 1);
        }
        return w;
    }

    private static void Matches(SimWorld w, IReadOnlySet<int> said, Func<bool> build, int atLeast = 1)
    {
        var before = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned }).Select(b => (b!.Id, b.Cell)).ToList();
        Assert.True(said.Count >= atLeast, $"{said.Count} said to go");
        Assert.True(build());
        Assert.Equal(before.Where(b => w.BuildingOn(b.Cell) is not { Kind: BuildingKind.Zoned } now || now.Id != b.Id).Select(b => b.Id).Order(), said.Order());
    }

    [Fact]
    public void AFacility()
    {
        var w = Town();
        Matches(w, w.DisplacedByLot(new(40, Y + 1), BuildingKind.PowerPlant), () => w.PlaceUtility(new(40, Y + 1), BuildingKind.PowerPlant), 4);
    }

    [Fact]
    public void AStation()
    {
        var w = Town();
        Matches(w, w.DisplacedByLot(new(40, Y + 1), BuildingKind.MetroStation), () => w.PlaceStation(new(40, Y + 1)));
    }

    [Fact]
    public void ABuildingThatMoves_NotItself()
    {
        var w = Town();
        Assert.True(w.PlaceUtility(new(40, Y + 1), BuildingKind.PowerPlant));
        var plant = w.BuildingOn(new(40, Y + 1))!.Id;
        // one column on, half of it over its own old place
        var said = w.DisplacedByLot(new(41, Y + 1), BuildingKind.PowerPlant, plant);
        Assert.DoesNotContain(plant, said);
        Matches(w, said, () => w.MoveBuilding(plant, new(41, Y + 1)), 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARoad_OnTheGroundOrAbove(bool raised)
    {
        var w = Town();
        Int2 a = new(45, Y - 3), b = new(45, Y + 3);
        if (raised) Matches(w, w.DisplacedByDeck(a, b), () => w.PlaceDeck(a, b, 2), 4);
        else Matches(w, w.DisplacedByRoad(a, b, 2), () => w.PlaceRoad(a, b, 2), 4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AOneWayRoad(bool raised)
    {
        var w = Town();
        Int2 a = new(45, Y - 3), b = new(45, Y + 3);
        Matches(w, w.DisplacedByOneWay(a, b, raised), () => w.PlaceOneWay(a, b, raised), 4);
        // turning it takes nothing away
        Assert.Empty(w.DisplacedByOneWay(b, a, raised));
        Assert.Empty(w.DisplacedByOneWay(a, a, raised));
    }

    [Fact]
    public void ARamp()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 10_000_000;
        Assert.True(w.PlaceRoad(new(30, Y), new(40, Y), 4));
        for (var x = 30; x <= 48; x++) MallTown.Grow(w, new(x, Y + 1), ZoneType.Residential, 1);
        MallTown.Grow(w, new(42, Y), ZoneType.Residential, 1);
        // straight on from where the street ends, up to a deck
        var ramp = w.RampFor(new(40, Y), Dir4.E, false);
        Assert.True(w.PlaceDeck(new(ramp.End.X, Y), new(ramp.End.X + 4, Y), 4));
        Assert.False(ramp.Side);
        Assert.Equal(Obstacle.None, w.WhyNoRamp(ramp));
        Matches(w, w.DisplacedByRamp(ramp), () => w.PlaceRamp(ramp));
    }

    [Fact]
    public void AnInterchange()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 10_000_000;
        var y = Grid.Size / 2;
        for (var x = SimWorld.HighwayX + 1; x <= SimWorld.StreetEndX; x++) MallTown.Grow(w, new(x, y - 1), ZoneType.Residential, 1);
        Int2 at = new(SimWorld.HighwayX, y);
        Matches(w, w.DisplacedByInterchange(at, InterchangeKind.Diamond), () => w.PlaceInterchange(at, InterchangeKind.Diamond));
    }

    [Fact]
    public void Zoning_SparesWhatIsOfTheSameUse()
    {
        var w = Town();
        Int2 a = new(32, Y - 2), b = new(37, Y + 2);
        // homes stay; six shops and twelve firms go
        Matches(w, w.DisplacedByZone(a, b, ZoneType.Residential), () => { w.PaintZone(a, b, ZoneType.Residential); return true; }, 18);
        // corner shops take the place of the homes and of the malls
        Int2 c = new(42, Y - 2), d = new(47, Y - 1);
        Matches(w, w.DisplacedByZone(c, d, ZoneType.Commercial, low: true), () => { w.PaintZone(c, d, ZoneType.Commercial, true); return true; }, 12);
    }

    [Fact]
    public void Industry_AndPastedZones()
    {
        var w = Town();
        Int2 a = new(32, Y - 2), b = new(37, Y + 2);
        Matches(w, w.DisplacedByIndustry(a, b, IndustryKind.Manufacturing), () => w.PaintIndustry(a, b, IndustryKind.Manufacturing), 18);
        var copied = w.CopyZones(new(42, Y - 2), new(47, Y - 1));
        Matches(w, w.DisplacedByPaste(new(50, Y + 1), copied), () => w.PasteZones(new(50, Y + 1), copied), 12);
    }
}
