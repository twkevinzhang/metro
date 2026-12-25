namespace OpenCity.Sim.Tests;

public class ZoneMapTests
{
    private readonly ZoneMap _map = new();

    private (ZoneType, bool, IndustryKind) this[int cell] => (_map.Zones[cell], _map.Low[cell], _map.Industry[cell]);

    [Fact]
    public void CornerShops_AreForCommercialLandOnly()
    {
        _map.Paint(1, ZoneType.Residential, low: true);
        _map.Paint(2, ZoneType.Commercial, low: true);
        _map.Paint(3, ZoneType.Industrial, low: true);
        _map.Paint(4, ZoneType.None, low: true);
        Assert.Equal((ZoneType.Residential, false, IndustryKind.None), this[1]);
        Assert.Equal((ZoneType.Commercial, true, IndustryKind.None), this[2]);
        Assert.Equal((ZoneType.Industrial, false, IndustryKind.Manufacturing), this[3]);
        Assert.Equal((ZoneType.None, false, IndustryKind.None), this[4]);
    }

    [Fact]
    public void PlainIndustry_LeavesPreparedLandAsItIs()
    {
        _map.Paint(1, ZoneType.Residential, low: true);
        _map.Prepare(1, IndustryKind.Electronics);
        Assert.Equal((ZoneType.Industrial, false, IndustryKind.Electronics), this[1]);
        _map.Paint(1, ZoneType.Industrial, low: false);
        Assert.Equal(IndustryKind.Electronics, _map.Industry[1]);
        _map.Paint(1, ZoneType.Residential, low: false);
        Assert.Equal(IndustryKind.None, _map.Industry[1]);
        _map.Prepare(1, IndustryKind.Logistics);
        _map.Clear(1);
        Assert.Equal((ZoneType.None, false, IndustryKind.None), this[1]);
    }

    [Fact]
    public void ASavedMap_ComesBackTheSame()
    {
        _map.Paint(1, ZoneType.Residential, low: true);
        _map.Paint(2, ZoneType.Commercial, low: true);
        _map.Prepare(3, IndustryKind.Headquarters);
        var loaded = new ZoneMap();
        loaded.Restore([.. _map.Zones.Select(z => (byte)z)], [.. _map.Low.Select(l => (byte)(l ? 1 : 0))], [.. _map.Industry.Select(k => (byte)k)]);
        Assert.Equal(_map.Zones, loaded.Zones);
        Assert.Equal(_map.Low, loaded.Low);
        Assert.Equal(_map.Industry, loaded.Industry);
    }

    [Fact]
    public void AnOldSave_HasFactoriesAndFlats()
    {
        var zones = new byte[Grid.CellCount];
        (zones[1], zones[2]) = ((byte)ZoneType.Residential, (byte)ZoneType.Industrial);
        _map.Restore(zones, null, null);
        Assert.Equal((ZoneType.Residential, false, IndustryKind.None), this[1]);
        Assert.Equal((ZoneType.Industrial, false, IndustryKind.Manufacturing), this[2]);
    }

    [Fact]
    public void Leftovers_OnOtherLand_AreNotTakenOver()
    {
        byte[] zones = new byte[Grid.CellCount], low = new byte[Grid.CellCount], industry = new byte[Grid.CellCount];
        (low[1], industry[1]) = (1, (byte)IndustryKind.Logistics);            // no zone at all
        (zones[2], industry[2]) = ((byte)ZoneType.Industrial, 200);           // a kind nobody knows
        (zones[3], low[3]) = ((byte)ZoneType.Industrial, 1);
        (zones[4], low[4]) = ((byte)ZoneType.Residential, 1);                 // homes came in two densities once
        _map.Restore(zones, low, industry);
        Assert.Equal((ZoneType.None, false, IndustryKind.None), this[1]);
        Assert.Equal((ZoneType.Industrial, false, IndustryKind.Manufacturing), this[2]);
        Assert.Equal((ZoneType.Industrial, false, IndustryKind.Manufacturing), this[3]);
        Assert.Equal((ZoneType.Residential, false, IndustryKind.None), this[4]);
    }
}
