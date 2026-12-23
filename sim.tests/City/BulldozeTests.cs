using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

/// <summary>Tearing down one field of the city's life and leaving the rest.</summary>
public class BulldozeTests
{
    private const int Y = 40;
    private static readonly Scope Roads = new(Roads: true), Buses = new(Buses: true, Kinds: [BuildingKind.BusDepot]);
    private static Int2 At(int x, int y = Y) => new(x, y);
    private static readonly Int2 From = At(30, 30), To = At(60, 50);

    /// <summary>A street with a deck, a ramp, two stops and a bus lane; homes, shops, industry, a depot and a clinic beside it.</summary>
    private static SimWorld Town()
    {
        var w = SimWorld.CreateNew(5);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(At(30), At(60), 4));
        Assert.True(w.PlaceDeck(At(40), At(50), 4));
        Assert.True(w.PlaceRamp(w.RampFor(At(43), Dir4.E, down: true)));
        Assert.True(w.ToggleBusStop(At(35)));
        Assert.True(w.ToggleBusStop(At(48)));
        Assert.True(w.PaintBusLane(At(31), At(38), true));
        w.PaintZone(At(30, 41), At(33, 41), ZoneType.Residential);
        w.PaintZone(At(34, 41), At(37, 41), ZoneType.Commercial);
        Assert.True(w.PaintIndustry(At(38, 41), At(39, 41), IndustryKind.Manufacturing));
        w.Build(At(31, 41));
        w.Build(At(35, 41));
        Assert.True(w.PlaceUtility(At(52, 41), BuildingKind.BusDepot));
        Assert.True(w.PlaceUtility(At(57, 41), BuildingKind.Clinic));
        return w;
    }

    private static int Zoned(SimWorld w, ZoneType z) => w.Zones.Count(x => x == z);
    private static int Standing(SimWorld w, Func<Building, bool> which) => w.Buildings.Count(b => b is not null && which(b));
    private static string Left(SimWorld w) =>
        $"roads={w.Roads.Lanes.Count(l => l > 0)} ramps={w.Roads.Ramps.Count} stops={w.Buses.Stops.Count} lanes={w.Roads.BusLane.Count(b => b)} homes={Zoned(w, ZoneType.Residential)}/{Standing(w, b => b.Kind == BuildingKind.Zoned && b.Zone == ZoneType.Residential)} shops={Zoned(w, ZoneType.Commercial)}/{Standing(w, b => b.Kind == BuildingKind.Zoned && b.Zone == ZoneType.Commercial)} works={Zoned(w, ZoneType.Industrial)} depots={Standing(w, b => b.Kind == BuildingKind.BusDepot)} clinics={Standing(w, b => b.Kind == BuildingKind.Clinic)}";

    private static List<Int2> Lot(SimWorld w, BuildingKind kind)
    {
        var b = w.Buildings.Single(b => b?.Kind == kind)!;
        return [.. from dy in Enumerable.Range(0, b.Size) from dx in Enumerable.Range(0, b.Size) select b.Cell + new Int2(dx, dy)];
    }

    private static long Paid(SimWorld w, Scope only)
    {
        var before = w.Budget.Money;
        Assert.True(w.Bulldoze(From, To, only));
        return before - w.Budget.Money;
    }

    [Fact]
    public void AmongBuses_OnlyStopsLanesAndDepotsGo_AlsoBelowADeck()
    {
        var w = Town();
        var before = Left(w);
        // stops and lanes are taken away for nothing, as with their own tools
        Assert.Equal(Specs.BulldozeCost, Paid(w, Buses));
        Assert.Equal(before.Replace("stops=2", "stops=0").Replace("lanes=8", "lanes=0").Replace("depots=1", "depots=0"), Left(w));
    }

    [Fact]
    public void AmongRoads_HomesAndPublicBuildingsStay()
    {
        var w = Town();
        var before = Left(w);
        var after = $"stops=0 lanes=0{before[(before.IndexOf("lanes=8") + 7)..]}";
        // the top level goes first, then what was below it
        Paid(w, Roads);
        Assert.Empty(w.Roads.Ramps);
        Paid(w, Roads);
        Paid(w, Roads);
        for (var x = 30; x <= 60; x++) Assert.Equal((0, 0), (w.Roads.Lanes[Grid.Index(At(x))], w.Roads.Lanes[RoadNetwork.Deck(Grid.Index(At(x)))]));
        Assert.EndsWith(after, Left(w));
    }

    [Theory]
    [InlineData(ZoneType.Residential, "homes=4/1", "homes=0/0", 1)]
    [InlineData(ZoneType.Commercial, "shops=4/1", "shops=0/0", 1)]
    [InlineData(ZoneType.Industrial, "works=2", "works=0", 0)]
    public void AmongZones_OnlyThatZoneAndWhatGrewInItGo(ZoneType zone, string was, string now, int buildings)
    {
        var w = Town();
        var before = Left(w);
        Assert.Contains(was, before);
        Assert.Equal(buildings * Specs.BulldozeCost, Paid(w, new Scope(Zone: zone)));
        Assert.Equal(before.Replace(was, now), Left(w));
    }

    [Fact]
    public void AmongPublicBuildings_OnlyThatKindGoes()
    {
        var w = Town();
        var before = Left(w);
        Assert.Equal(Specs.BulldozeCost, Paid(w, new Scope(Kinds: [BuildingKind.Clinic])));
        Assert.Equal(before.Replace("clinics=1", "clinics=0"), Left(w));
    }

    [Fact]
    public void WhereThereIsNothingOfTheKind_NothingHappens_AndItSaysSo()
    {
        var w = Town();
        var before = Left(w);
        var money = w.Budget.Money;
        Assert.False(w.Bulldoze(At(31), At(33), new Scope(Kinds: [BuildingKind.Clinic])));
        Assert.Equal((before, money), (Left(w), w.Budget.Money));
    }

    /// <summary>What is shown beforehand is what goes.</summary>
    [Fact]
    public void ItTellsBeforehandWhichCellsItClears()
    {
        var w = Town();
        Assert.Equal(new[] { At(35), At(48) }.Concat(Enumerable.Range(31, 8).Select(x => At(x))).Concat(Lot(w, BuildingKind.BusDepot)).ToHashSet(), w.Doomed(From, To, Buses).Cells);
        Assert.Empty(w.Doomed(At(41), At(41), Buses).Cells);
        // without a field it is everything, whole lots included
        var clinic = Lot(w, BuildingKind.Clinic);
        Assert.Equal(clinic.ToHashSet(), w.Doomed(clinic[0], clinic[0], null).Cells);
    }
}
