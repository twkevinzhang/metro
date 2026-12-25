namespace OpenCity.Sim.Tests.City;

/// <summary>The people on the pavements: who they are, that they keep to them, and that the city does not notice.</summary>
public class StreetLifeTests
{
    private const float Everywhere = 1e6f;
    private static int Y => MallTown.Y;

    private readonly StreetLife _life = new();
    private readonly List<VehicleView> _cars = [];
    private readonly List<WalkerView> _seen = [];

    /// <summary>A town with a corner shop and a park among the homes, on a working day.</summary>
    private static SimWorld Town(bool metro = false)
    {
        using var s = new MemoryStream(metro ? AtFour.Value : AtNoon.Value);
        return SaveGame.Load(s);
    }

    private static readonly Lazy<byte[]> AtNoon = new(() => Saved(Build(false, 12))), AtFour = new(() => Saved(Build(true, 16)));

    private static byte[] Saved(SimWorld w)
    {
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        return s.ToArray();
    }

    private static SimWorld Build(bool metro, int hour)
    {
        var w = MallTown.Create(metro: metro);
        MallTown.Grow(w, new(35, Y - 2), ZoneType.Commercial, 1, low: true);
        w.PlaceRoad(new(27, Y - 3), new(48, Y - 3), 2);
        w.PlaceRoad(new(27, Y - 3), new(27, Y), 2);
        w.Prebuild(5);
        Assert.True(w.PlaceUtility(new(31, Y - 2), BuildingKind.Playground));
        // on the track there is already, near the factories
        if (metro) Assert.True(w.PlaceStation(new(68, Y - 2)));
        w.BeginLeap();
        while (w.Clock.MinuteOfDay != hour * 60) w.Step();
        w.EndLeap();
        Assert.True(w.Clock.Weekday < 5);
        return w;
    }

    private void Look(SimWorld w)
    {
        w.SnapshotVehicles(_cars);
        _life.Update(w, _cars, _seen, 0, 0, Everywhere, int.MaxValue, unhurried: true);
    }

    [Fact]
    public void AtNoon_ResidentsStrollToTheShopAndThePark()
    {
        var w = Town();
        Look(w);
        Assert.NotEmpty(_seen);
        var shops = 0;
        var parks = 0;
        for (var i = 0; i < 3000; i++)
        {
            w.Step();
            if (i % 10 != 0) continue;
            Look(w);
            foreach (var p in _life.Walkers)
            {
                Assert.Equal(p.Resident, w.People.TryResolve(p.Token, out var r) ? r : -2);
                var to = w.BuildingAt[Grid.Neighbor(p.To.Cell, p.To.Side)];
                if (w.Buildings[to]!.IsCornerShop) shops++;
                else if (w.Buildings[to]!.Kind == BuildingKind.Playground) parks++;
            }
        }
        Assert.True(shops > 0 && parks > 0, $"shop {shops}, park {parks}");
    }

    [Fact]
    public void NobodyIsInTwoPlaces_AndNobodyJumps()
    {
        var w = Town(metro: true);
        var before = new Dictionary<int, (float X, float Z)>();
        var riders = 0;
        // on until most have come home from work
        for (var i = 0; i < 9000; i++)
        {
            w.Step();
            if (i % 5 != 0) continue;
            Look(w);
            Assert.Equal(_seen.Count, _seen.Select(p => p.Look).Distinct().Count());
            foreach (var p in _seen)
                if (p.Gone > 20 && before.TryGetValue(p.Look, out var was))
                {
                    // those who have only a few cells to go may have to run a long way round to be there in time
                    var walker = _life.Walkers.First(q => q.Resident == p.Look);
                    var pace = walker.Path!.Length / (float)(walker.Due - walker.Left);
                    var moved = MathF.Abs(p.X - was.X) + MathF.Abs(p.Z - was.Z);
                    Assert.True(moved < 3 + pace * 3, $"from {was} to {p}, {moved} at {pace}, way {walker.Path.Length} from {walker.From} to {walker.To}");
                }
            before = _seen.ToDictionary(p => p.Look, p => (p.X, p.Z));
            riders = Math.Max(riders, _life.Walkers.Count(p => p.To.Side >= 0 && w.Buildings[w.BuildingAt[Grid.Neighbor(p.To.Cell, p.To.Side)]]!.Kind == BuildingKind.MetroStation));
        }
        Assert.True(riders > 0);
    }

    [Fact]
    public void WatchingChangesNothing()
    {
        SimWorld watched = Town(metro: true), alone = Town(metro: true);
        for (var i = 0; i < 6000; i++)
        {
            watched.Step();
            alone.Step();
            if (i % 7 == 0) Look(watched);
        }
        Assert.True(Saved(alone).AsSpan().SequenceEqual(Saved(watched)));
    }

    [Fact]
    public void AfterLoading_AboutAsManyAreOut()
    {
        var w = Town();
        Look(w);
        for (var i = 0; i < 3000; i++)
        {
            w.Step();
            if (i % 50 == 0) Look(w);
        }
        var before = _life.Walkers.Count();
        using var s = new MemoryStream(Saved(w));
        var loaded = SaveGame.Load(s);
        Look(loaded);
        loaded.Step();
        Look(loaded);
        Assert.InRange(_life.Walkers.Count(), before * 0.9, before * 1.1);
    }

    [Fact]
    public void WhileTimeLeaps_NobodyIsThere_AndRightAfterwardsThereAre()
    {
        var w = Town();
        Look(w);
        w.BeginLeap();
        for (var i = 0; i < 100; i++) w.Step();
        Look(w);
        Assert.Empty(_seen);
        w.EndLeap();
        w.Step();
        Look(w);
        Assert.NotEmpty(_seen);
    }

    [Fact]
    public void WhatIsTornDown_TakesItsPeopleWithIt()
    {
        var w = Town();
        w.Budget.Money = 1_000_000;
        Look(w);
        void On(int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                w.Step();
                Look(w);
            }
        }
        On(200);
        // the street in the middle, the shop, homes, then everything
        w.Bulldoze(new(38, Y), new(38, Y));
        On(100);
        w.Bulldoze(new(35, Y - 2), new(35, Y - 2));
        On(100);
        for (var x = 28; x < 48; x++)
        {
            w.Bulldoze(new(x, Y - 1), new(x, Y - 1));
            w.Bulldoze(new(x, Y), new(x, Y));
            On(5);
        }
        On(300);
        Assert.Equal(0, w.Roads.Lanes[Grid.Index(38, Y)]);
        Assert.All(_life.Walkers, p => Assert.True(w.Roads.IsRoad(p.From.Cell) && w.Roads.IsRoad(p.To.Cell)));
    }

    [Fact]
    public void WhenTheStreetsChange_TheOthersWalkOn()
    {
        var w = Town();
        w.Budget.Money = 1_000_000;
        Look(w);
        var before = _seen.ToDictionary(p => p.Look);
        Assert.True(before.Count > 3);
        // a street elsewhere: nobody's way is touched
        Assert.True(w.PlaceRoad(new(60, Y + 20), new(64, Y + 20), 2));
        w.Step();
        Look(w);
        var still = _seen.Where(p => before.ContainsKey(p.Look)).ToList();
        Assert.True(still.Count > before.Count * 0.8);
        Assert.All(still, p => Assert.True(MathF.Abs(p.X - before[p.Look].X) + MathF.Abs(p.Z - before[p.Look].Z) < 3));
    }

    [Fact]
    public void WhenTheirHomesAreGone_NobodyWalksThereFromTheStation()
    {
        var w = Town(metro: true);
        w.Budget.Money = 1_000_000;
        StreetLife.Walker? home = null;
        for (var i = 0; i < 12000 && home is null; i++)
        {
            w.Step();
            if (i % 10 != 0) continue;
            Look(w);
            home = _life.Walkers.FirstOrDefault(p => p.Resident >= 0 && p.Path is not null && w.People.Home[p.Resident] is >= 0 and var id && w.Buildings[id] is { } b && b.AccessCell == p.To.Cell && w.BuildingAt[Grid.Neighbor(p.From.Cell, p.From.Side)] is >= 0 and var from && w.Buildings[from]!.Kind == BuildingKind.MetroStation);
        }
        Assert.NotNull(home);
        var lot = Grid.FromIndex(Grid.Neighbor(home.To.Cell, home.To.Side));
        Assert.True(w.Bulldoze(lot, lot));
        for (var i = 0; i < 12; i++) w.Step();
        Look(w);
        Assert.DoesNotContain(_life.Walkers, p => p.To == home.To && !p.Lost);
    }

    [Fact]
    public void TheNearestAreShown_WhenThereAreTooMany()
    {
        var w = Town();
        Look(w);
        Assert.True(_seen.Count > 3, $"{_seen.Count}");
        var middle = new Int2(35, Y);
        float x = middle.X * 24, z = middle.Y * 24;
        var far = _seen.Select(p => MathF.Sqrt((p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z))).Order().ToList();
        _life.Update(w, _cars, _seen, x, z, Everywhere, 3, unhurried: true);
        Assert.Equal(3, _seen.Count);
        Assert.Equal(far[2], _life.Reach, 0.5f);
    }
}
