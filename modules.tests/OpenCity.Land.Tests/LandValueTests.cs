namespace OpenCity.Sim.Tests;

/// <summary>Buildings one cell large, on a map with nothing else.</summary>
internal sealed class FakeLand : IBuildings
{
    public readonly int[] At = new int[Grid.CellCount];
    public readonly List<LandState?> States = [];
    private readonly List<Lot> _lots = [];

    public FakeLand() => Array.Fill(At, -1);

    public LandState Put(int x, int y, float own, BuildingKind kind = BuildingKind.Zoned)
    {
        var id = _lots.Count;
        _lots.Add(new Lot(id, 0, new(x, y), 1, kind, kind == BuildingKind.Zoned ? ZoneType.Residential : ZoneType.None, IndustryKind.None, false, -1));
        var state = new LandState { OwnValue = own };
        States.Add(state);
        At[Grid.Index(x, y)] = id;
        return state;
    }

    public float ValueAt(int x, int y, float lift = 0, ZoneType zone = ZoneType.Industrial, bool shopNear = false) =>
        LandValue.At(Grid.Index(x, y), zone, lift, shopNear, this, States, At);

    public int Count => _lots.Count;
    public bool Exists(int id) => id >= 0 && id < Count;
    public Lot Lot(int id) => _lots[id];
    public byte Level(int id) => States[id]!.Level;
    public int Occupants(int id) => 0;
    public int Capacity(int id) => 0;
    public bool Abandoned(int id) => States[id]!.Abandoned;
    public bool HasUtilities(int id) => true;
}

public class LandValueTests
{
    private static float Under(float own, float lift, ZoneType zone = ZoneType.Residential, bool shopNear = true)
    {
        var s = new LandState { OwnValue = own };
        LandValue.Revalue(s, zone, lift, shopNear);
        Assert.Equal(own, s.OwnValue);
        return s.LandValue;
    }

    [Fact]
    public void Homes_WithoutAShopNearby_HitACeiling()
    {
        Assert.Equal(0.70f, Under(0.95f, 0, shopNear: false));
        Assert.Equal(0.95f, Under(0.95f, 0, shopNear: true));
        Assert.Equal(0.6f, Under(0.6f, 0, shopNear: false));
    }

    [Theory]
    [InlineData(ZoneType.Commercial)]
    [InlineData(ZoneType.Industrial)]
    public void ShopsAndFirms_HaveNoCeiling(ZoneType zone) => Assert.Equal(0.95f, Under(0.95f, 0, zone, shopNear: false));

    [Fact]
    public void Surroundings_AddToWhatABuildingEarns_WithinBounds()
    {
        Assert.Equal(0.7f, Under(0.5f, 0.2f));
        Assert.Equal(1f, Under(0.9f, 0.3f));
        Assert.Equal(0.1f, Under(0.2f, -0.4f));
    }

    [Fact]
    public void Lift_IsWaterPlacesAndStations()
    {
        Assert.Equal(0f, LandValue.Lift(false, 0, 0));
        Assert.Equal(0.08f, LandValue.Lift(true, 0, 0));
        Assert.Equal(0.08f + 0.1f + 0.05f, LandValue.Lift(true, 0.1f, 0.05f));
        Assert.Equal(-0.2f, LandValue.Lift(false, -0.2f, 0));
    }

    [Fact]
    public void EmptyLand_FollowsTheBuildingsAround()
    {
        var land = new FakeLand();
        Assert.Equal(0.5f, land.ValueAt(50, 50));
        Assert.Equal(0.7f, land.ValueAt(50, 50, lift: 0.2f));
        land.Put(53, 53, 0.8f);         // six steps away
        land.Put(54, 53, 0.1f);         // seven
        Assert.Equal(0.8f, land.ValueAt(50, 50));
        land.Put(50, 51, 0.4f);
        Assert.Equal(0.6f, land.ValueAt(50, 50), 5);
    }

    [Fact]
    public void EmptyLand_IgnoresDerelictAndHandPlacedBuildings()
    {
        var land = new FakeLand();
        land.Put(51, 50, 0.9f).Abandoned = true;
        land.Put(49, 50, 0.9f, BuildingKind.SmallPark);
        Assert.Equal(0.5f, land.ValueAt(50, 50));
    }

    [Fact]
    public void EmptyLand_MayBeWorthNothing_AndHomesNeedTheirShopThereToo()
    {
        var land = new FakeLand();
        Assert.Equal(0f, land.ValueAt(0, 0, lift: -0.6f));
        land.Put(51, 50, 0.95f);
        Assert.Equal(0.70f, land.ValueAt(50, 50, zone: ZoneType.Residential));
        Assert.Equal(0.95f, land.ValueAt(50, 50, zone: ZoneType.Residential, shopNear: true));
        Assert.Equal(0.95f, land.ValueAt(50, 50, zone: ZoneType.Commercial));
    }

    [Theory]
    [InlineData(true, false, 0f)]
    [InlineData(false, false, 0.15f)]
    [InlineData(true, true, 0.2f)]
    [InlineData(false, true, 0.15f + 0.2f)]
    public void MissingServices_CostValue(bool sewered, bool trash, float penalty) => Assert.Equal(penalty, LandValue.ServicePenalty(sewered, trash));

    [Fact]
    public void Penalties_ComeOffOneAfterTheOther()
    {
        const float penalty = 0.15f + 0.2f;
        var differs = 0;
        for (var gap = 0.01f; gap < 0.4f; gap += 0.013f)
        {
            Assert.Equal(0.9f - penalty - gap, LandValue.EarnedAtWork(0.9f, penalty, gap));
            if (0.9f - penalty - gap != 0.9f - (penalty + gap)) differs++;
        }
        Assert.True(differs > 0); // otherwise this would say nothing about the order
    }

    [Theory]
    [InlineData(0.6f, 0.8f, 0.7f)]
    [InlineData(0.6f, 1.5f, 0.8f)]   // a day is worth 1 at most
    [InlineData(0.6f, -2f, 0.35f)]   // and 0.1 at least
    public void OneDay_MovesABuildingHalfWay(float own, float earned, float after)
    {
        var s = new LandState { OwnValue = own, LandValue = 0.42f };
        LandValue.CloseDay(s, earned);
        Assert.Equal(after, s.OwnValue, 5);
        Assert.Equal(0.42f, s.LandValue); // until it is valued again
    }

    [Theory]
    [InlineData(0.44f, 1)]
    [InlineData(0.45f, 2)]
    [InlineData(0.71f, 2)]
    [InlineData(0.72f, 3)]
    public void Value_HasThreeClasses(float value, int tier) => Assert.Equal(tier, LandValue.Tier(value));
}
