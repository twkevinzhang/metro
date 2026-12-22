namespace OpenCity.Sim.Tests;

/// <summary>Corner shops serve the homes around them, one to a neighbourhood.</summary>
public class CornerShopsTests
{
    private static readonly int Plot = Grid.Index(50, 81);

    private static int AddShop(ShopTown t, int x, int staff = 2) => t.Add(ZoneType.Commercial, x, people: staff, low: true);

    [Fact]
    public void ShopInBusiness_ServesFiveCellsAround()
    {
        var t = new ShopTown();
        var shop = AddShop(t, 50);
        Assert.True(t.CornerShops.Cover([shop]));
        Assert.Equal((true, false), (t.CornerShops.Near[Grid.Index(55, 81)], t.CornerShops.Near[Grid.Index(56, 81)]));
        Assert.Equal(t.CornerShops.Near, t.CornerShops.Planned);
        Assert.False(t.CornerShops.Cover([shop]));     // nothing new
    }

    [Fact]
    public void ShopWithoutStaff_IsPlannedOnly_AndADerelictOneIsNothing()
    {
        var t = new ShopTown();
        var shop = AddShop(t, 50, staff: 0);
        Assert.False(t.CornerShops.Cover([shop]));
        Assert.Equal((false, true), (t.CornerShops.Near[Plot], t.CornerShops.Planned[Plot]));
        t.All[shop]!.People = 1;
        Assert.True(t.CornerShops.Cover([shop]));
        t.All[shop]!.Dark = true;
        Assert.True(t.CornerShops.Cover([shop]));
        Assert.True(t.CornerShops.Planned[Plot]);
        t.All[shop]!.Abandoned = true;
        Assert.False(t.CornerShops.Cover([shop]));
        Assert.False(t.CornerShops.Planned[Plot]);
    }

    [Fact]
    public void OnePerNeighbourhood()
    {
        var t = new ShopTown();
        Assert.Equal(IndustryBlock.Customers, t.CornerShops.BlockAt(Plot));
        var home = t.Add(ZoneType.Residential, 52);
        Assert.Equal(IndustryBlock.None, t.CornerShops.BlockAt(Plot));
        t.CornerShops.Plan(t.Lot(AddShop(t, 54)));     // just built, before anything is counted again
        Assert.Equal(IndustryBlock.ShopNearby, t.CornerShops.BlockAt(Plot));
        // one home out of the other's reach is enough
        t.Add(ZoneType.Residential, 47);
        Assert.Equal(IndustryBlock.None, t.CornerShops.BlockAt(Plot));
        t.All[home]!.Abandoned = true;
        Assert.Equal(IndustryBlock.Customers, t.CornerShops.BlockAt(Grid.Index(54, 81)));
    }

    [Fact]
    public void HomesWithoutShop_ListsThoseInReachThatHaveNone()
    {
        var t = new ShopTown();
        foreach (var x in new[] { 45, 48, 55, 56 }) t.Add(ZoneType.Residential, x);
        t.Add(ZoneType.Industrial, 51);
        t.All[t.Add(ZoneType.Residential, 52)]!.Abandoned = true;
        List<Int2> found = [new(1, 1)];
        t.CornerShops.HomesWithoutShop(new(50, 81), found);
        Assert.Equal([new(45, 81), new(48, 81), new(55, 81)], found);
        t.CornerShops.Cover([AddShop(t, 43)]);
        t.CornerShops.HomesWithoutShop(new(50, 81), found);
        Assert.Equal([new(55, 81)], found);
    }

    [Fact]
    public void AtTheEdgeOfTheMap_NothingLiesBeyond()
    {
        var t = new ShopTown();
        t.Add(ZoneType.Residential, 1, y: 0);
        var shop = t.Add(ZoneType.Commercial, 0, low: true, y: 0);
        Assert.Equal(4, t.CornerShops.ResidentsServed(t.Lot(shop)));
        Assert.Equal(IndustryBlock.None, t.CornerShops.BlockAt(0));
    }

    [Theory]
    [InlineData(1, 299, true)]
    [InlineData(1, 300, false)]
    [InlineData(2, 599, true)]
    [InlineData(2, 600, false)]
    public void Growth_NeedsResidentsInReach(int level, int residents, bool lacks)
    {
        var t = new ShopTown();
        var shop = t.Lot(AddShop(t, 50));
        t.Add(ZoneType.Residential, 45, people: residents - 100);
        t.Add(ZoneType.Residential, 55, people: 100);
        t.Add(ZoneType.Residential, 56, people: 1000);      // too far
        t.Add(ZoneType.Industrial, 51, people: 1000);
        t.All[t.Add(ZoneType.Residential, 52, people: 1000)]!.Abandoned = true;
        Assert.Equal(residents, t.CornerShops.ResidentsServed(shop));
        Assert.Equal(lacks, t.CornerShops.LacksHomes(shop, level));
    }
}
