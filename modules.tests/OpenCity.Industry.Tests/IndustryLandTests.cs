namespace OpenCity.Sim.Tests;

public class IndustryLandTests
{
    private readonly RoadNetwork _roads = new();
    private readonly IndustryKind[] _kinds = new IndustryKind[Grid.CellCount];
    private readonly int[] _buildingAt = new int[Grid.CellCount];
    private readonly IndustryLand _land;

    public IndustryLandTests()
    {
        Array.Fill(_buildingAt, -1);
        _land = new IndustryLand(_roads, _kinds, _buildingAt);
    }

    private void Prepare(IndustryKind kind, int x0, int y0, int x1, int y1)
    {
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
            _kinds[Grid.Index(x, y)] = kind;
    }

    private IndustryBlock[] Blocks(float education = 0)
    {
        var blocks = new IndustryBlock[Grid.CellCount];
        for (var i = 0; i < blocks.Length; i++) blocks[i] = _land.BlockAt(i, education, 0);
        return blocks;
    }

    [Fact]
    public void HighwayDistance_IsCountedInCells_AndOnlyLookedUpAgainWhenRoadsChange()
    {
        Assert.Equal(int.MaxValue, _land.HighwayDistance(Grid.Index(40, 70)));
        _roads.Highway[Grid.Index(10, 70)] = true;
        Assert.Equal(int.MaxValue, _land.HighwayDistance(Grid.Index(40, 70)));
        _land.RoadsChanged();
        Assert.Equal((0, 30, 33), (_land.HighwayDistance(Grid.Index(10, 70)), _land.HighwayDistance(Grid.Index(40, 70)), _land.HighwayDistance(Grid.Index(40, 73))));
    }

    [Fact]
    public void Logistics_StaysWithin30CellsOfTheHighway()
    {
        _roads.Highway[Grid.Index(10, 70)] = true;
        Prepare(IndustryKind.Logistics, 40, 70, 41, 70);
        Assert.Equal(IndustryBlock.None, _land.BlockAt(Grid.Index(40, 70), 0, 0));
        Assert.Equal(IndustryBlock.Highway, _land.BlockAt(Grid.Index(41, 70), 0, 0));
        Assert.Equal(IndustryBlock.NotIndustry, _land.BlockAt(Grid.Index(42, 70), 0, 0));
    }

    [Fact]
    public void KindBlock_NamesWhatKeepsAWholeKindAway()
    {
        Assert.Equal(IndustryBlock.None, _land.KindBlock(IndustryKind.Manufacturing, 0, Blocks()));
        Assert.Equal(IndustryBlock.None, _land.KindBlock(IndustryKind.Logistics, 0, Blocks())); // no land yet, so nothing is wrong with it
        Assert.Equal(IndustryBlock.Education, _land.KindBlock(IndustryKind.Electronics, 0, Blocks()));
        Prepare(IndustryKind.Logistics, 80, 80, 81, 80);
        Assert.Equal(IndustryBlock.Highway, _land.KindBlock(IndustryKind.Logistics, 0, Blocks()));
        // one good cell is enough, unless something stands on it
        _roads.Highway[Grid.Index(50, 80)] = true;
        _land.RoadsChanged();
        Assert.Equal(IndustryBlock.None, _land.KindBlock(IndustryKind.Logistics, 0, Blocks()));
        _buildingAt[Grid.Index(80, 80)] = 0;
        Assert.Equal(IndustryBlock.Highway, _land.KindBlock(IndustryKind.Logistics, 0, Blocks()));
    }

    [Fact]
    public void IdleLand_IsReportedAfterFiveDays_AsOneBlock()
    {
        Prepare(IndustryKind.Manufacturing, 80, 80, 82, 82);
        Prepare(IndustryKind.Manufacturing, 100, 80, 107, 80); // eight cells: too small to matter
        Prepare(IndustryKind.Electronics, 120, 80, 122, 82); // blocked, which is told elsewhere
        for (var day = 0; day < 5; day++) _land.CountIdleDay();
        Assert.Empty(_land.IdleBlocks(Blocks()));
        _land.CountIdleDay();
        var block = Assert.Single(_land.IdleBlocks(Blocks()));
        Assert.Equal(
            from y in Enumerable.Range(80, 3) from x in Enumerable.Range(80, 3) select Grid.Index(x, y),
            block.Order());

        // built on for a day, the cell starts counting again
        _buildingAt[Grid.Index(81, 81)] = 0;
        Assert.Empty(_land.IdleBlocks(Blocks()));
        _land.CountIdleDay();
        _buildingAt[Grid.Index(81, 81)] = -1;
        for (var day = 0; day < 5; day++) _land.CountIdleDay();
        Assert.Empty(_land.IdleBlocks(Blocks()));
        _land.CountIdleDay();
        Assert.Single(_land.IdleBlocks(Blocks()));
    }

    [Fact]
    public void IdleDays_StopCountingAt255()
    {
        Prepare(IndustryKind.Manufacturing, 80, 80, 82, 82);
        for (var day = 0; day < 300; day++) _land.CountIdleDay();
        Assert.Single(_land.IdleBlocks(Blocks()));
    }
}
