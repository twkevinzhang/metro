namespace OpenCity.Sim.Tests.City;

/// <summary>How the staff of a workplace come in, and where they are; and that the city does not notice being watched.</summary>
public class CommuteWatchTests
{
    private const int Hour = MallTown.Day / 24;
    private static int Y => MallTown.Y;

    private readonly CommuteWatch _watch = new();
    private readonly StreetLife _life = new();
    private readonly List<VehicleView> _cars = [];
    private readonly List<WalkerView> _seen = [];

    /// <summary>Homes, factories, a metro and buses alongside, and a factory among the homes, before dawn on a working day.</summary>
    private static SimWorld Town()
    {
        using var s = new MemoryStream(BeforeDawn.Value);
        return SaveGame.Load(s);
    }

    private static readonly Lazy<byte[]> BeforeDawn = new(() =>
    {
        var w = MallTown.Create(metro: true);
        // on the track there is already, near the factories
        Assert.True(w.PlaceStation(new(68, Y - 2)));
        var near = MallTown.Grow(w, new(46, Y - 1), ZoneType.Industrial, 2);
        for (var i = 0; i < 12; i++) w.NewResident(w.At(43 - i % 4).Id, near.Id);
        Assert.True(w.PlaceUtility(new(102, Y + 1), BuildingKind.BusDepot));
        Int2[] stops = [new(29, Y), new(33, Y), new(72, Y), new(75, Y)];
        foreach (var s in stops) Assert.True(w.ToggleBusStop(s));
        Assert.True(w.CreateBusLine(stops, loop: false));
        w.SetLineBuses(w.Buses.Lines[0].Id, 8);
        w.Prebuild(5);
        w.BeginLeap();
        while (w.Clock.Day < 1 || w.Clock.HourOfDay < 4) w.Step();
        w.EndLeap();
        Assert.True(w.Clock.Weekday < 5);
        using var s2 = new MemoryStream();
        SaveGame.Save(w, s2);
        return s2.ToArray();
    });

    private void Look(SimWorld w, int firm)
    {
        w.SnapshotVehicles(_cars);
        _watch.Follow(w, firm);
        _life.Update(w, _cars, _seen, 0, 0, 0, 0, unhurried: true, only: _watch.OnTheWay);
        _watch.Locate(w, _cars, _life);
    }

    private static IEnumerable<Building> Firms(SimWorld w) => w.Buildings.Where(b => CommuteWatch.HasCommuters(b) && b!.Zone != ZoneType.Residential)!;

    private static int UnderWay(SimWorld w, int firm) =>
        Enumerable.Range(0, w.People.Capacity).Count(r => w.People.Alive[r] && w.People.Job[r] == firm && w.People.State[r] is ResidentState.ToWork or ResidentState.ToHome);

    [Fact]
    public void EverybodyHasAWay_AndEveryWayIsUsedSomewhere()
    {
        var w = Town();
        var all = new int[4];
        foreach (var b in Firms(w))
        {
            _watch.Follow(w, b.Id);
            Assert.Equal(b.Occupants, _watch.ByMode.Sum() + _watch.Unreachable);
            Assert.Equal(0, _watch.Unreachable);
            for (var m = 0; m < 4; m++)
            {
                all[m] += _watch.ByMode[m];
                // no stretch is used by more people than come at all, and each way that is used is drawn
                var mine = _watch.Stretches.Where(s => s.Mode == (ShopMode)m).ToList();
                if (_watch.ByMode[m] > 0) Assert.NotEmpty(mine);
                Assert.All(mine, s => Assert.InRange(s.People, 1, 4 * b.Occupants));
            }
            Assert.All(_watch.Ends, h => Assert.Equal(ZoneType.Residential, w.Buildings[h]!.Zone));
        }
        Assert.All(all, n => Assert.True(n > 0, string.Join(' ', all)));
    }

    /// <summary>Everybody goes home again; so the ways hang together: at the firm's door all the drivers come in.</summary>
    [Fact]
    public void AtTheDoor_AllTheDriversComeTogether()
    {
        var w = Town();
        var firm = Firms(w).First(b => { _watch.Follow(w, b.Id); return _watch.ByMode[0] > 1; });
        var c = Grid.FromIndex(firm.AccessCell);
        var at = new System.Numerics.Vector3((c.X + 0.5f) * 24, 0, (c.Y + 0.5f) * 24);
        Assert.Equal(_watch.ByMode[0], _watch.Stretches.Where(s => s.Mode == ShopMode.Car && (s.A == at || s.B == at)).Sum(s => s.People));
    }

    [Fact]
    public void TheWayTheyCameLast_IsShown_UnlessItIsGone()
    {
        var w = Town();
        // near the station in the east
        var firm = Firms(w).MaxBy(b => { _watch.Follow(w, b.Id); return _watch.ByMode[(int)ShopMode.Metro]; })!;
        _watch.Follow(w, firm.Id);
        Assert.True(_watch.ByMode[(int)ShopMode.Metro] > 0);
        var staff = Enumerable.Range(0, w.People.Capacity).Where(r => w.People.Alive[r] && w.People.Job[r] == firm.Id && w.People.Home[r] >= 0).ToList();
        foreach (var r in staff) w.People.WorkRide[r] = ShopMode.Car;
        _watch.Follow(w, -1);
        _watch.Follow(w, firm.Id);
        Assert.True(_watch.ByMode[(int)ShopMode.Car] >= staff.Count);
        foreach (var r in staff) w.People.WorkRide[r] = ShopMode.Metro;
        _watch.Follow(w, -1);
        _watch.Follow(w, firm.Id);
        var before = _watch.Version;
        Assert.True(_watch.ByMode[(int)ShopMode.Metro] > 0);
        w.DeleteMetroLine(w.Metro.Lines[0].Id);
        _watch.Follow(w, firm.Id);
        Assert.NotEqual(before, _watch.Version);
        Assert.Equal((0, firm.Occupants), (_watch.ByMode[(int)ShopMode.Metro], _watch.ByMode.Sum()));
    }

    [Fact]
    public void ShoppingLeavesTheWayToWorkAlone()
    {
        var w = Town();
        w.RunTo(1, 12);
        var r = Enumerable.Range(0, w.People.Capacity).First(r => w.People.Alive[r] && w.People.State[r] == ResidentState.Work);
        var came = w.People.WorkRide[r];
        Assert.Equal(w.People.Ride[r], came);
        w.People.Ride[r] = came == ShopMode.Car ? ShopMode.Bus : ShopMode.Car;
        Assert.Equal(came, w.People.WorkRide[r]);
    }

    [Fact]
    public void WhoeverIsOnTheWay_IsSomewhere()
    {
        var w = Town();
        var firms = Firms(w).Select(b => b.Id).ToArray();
        // with a space at every door they would all drive: half of the firms have none left
        for (var i = 0; i < firms.Length; i += 2)
            while (w.Parks.Take(firms[i], staff: false) >= 0) { }
        Look(w, firms[0]);
        Assert.Equal((0, 0), (_watch.UnderWay, _watch.Marks.Count));
        var kinds = new HashSet<CommuteMarkKind>();
        for (var i = 0; w.Clock.HourOfDay < 10; i++)
        {
            w.Step();
            if (i % 25 != 0) continue;
            var firm = firms[i / 25 % firms.Length];
            Look(w, firm);
            Assert.Equal(UnderWay(w, firm), _watch.UnderWay);
            Assert.Equal(_watch.UnderWay, _watch.Marks.Sum(m => m.People));
            Assert.All(_watch.Marks, m => Assert.True(m.At.X > 0 && m.At.Z > 0 || m.Kind is CommuteMarkKind.Car or CommuteMarkKind.Train));
            kinds.UnionWith(_watch.Marks.Select(m => m.Kind));
        }
        foreach (var k in new[] { CommuteMarkKind.Walker, CommuteMarkKind.Car, CommuteMarkKind.Bus, CommuteMarkKind.Train, CommuteMarkKind.Stop, CommuteMarkKind.Station, CommuteMarkKind.Door })
            Assert.Contains(k, kinds);
    }

    [Fact]
    public void WhileTimeLeaps_TheyAreCountedButNowhere()
    {
        var w = Town();
        var firm = Firms(w).MaxBy(b => b.Occupants)!.Id;
        w.BeginLeap();
        while (UnderWay(w, firm) == 0) w.Step();
        Look(w, firm);
        Assert.True(_watch.UnderWay > 0);
        Assert.Empty(_watch.Marks);
        Assert.NotEmpty(_watch.Stretches);
    }

    [Fact]
    public void FromAHome_TheWaysLeadToWork()
    {
        var w = Town();
        var homes = w.Buildings.Where(b => CommuteWatch.HasCommuters(b) && b!.Zone == ZoneType.Residential).ToArray();
        // one who works out of town, one who has no work yet
        w.NewResident(homes[0]!.Id, Residents.Outside);
        w.NewResident(homes[0]!.Id, Residents.None);
        foreach (var b in homes)
        {
            Look(w, b!.Id);
            var workers = Enumerable.Range(0, w.People.Capacity).Where(r => w.People.Alive[r] && w.People.Home[r] == b.Id && w.People.Worker[r]).ToArray();
            Assert.True(_watch.FromHome);
            Assert.Equal(workers.Length, _watch.ByMode.Sum() + _watch.Unreachable + _watch.Jobless);
            Assert.Equal(workers.Count(r => w.People.Job[r] == Residents.None), _watch.Jobless);
            Assert.Equal(workers.Select(r => w.People.Job[r]).Where(j => j >= 0).Distinct().Order(), _watch.Ends.Order());
        }
        // through the morning everybody of a home who is on the way is somewhere
        var most = 0;
        for (var i = 0; w.Clock.HourOfDay < 10; i++)
        {
            w.Step();
            if (i % 25 != 0) continue;
            Look(w, homes[i / 25 % homes.Length]!.Id);
            Assert.Equal(_watch.UnderWay, _watch.Marks.Sum(m => m.People));
            most = Math.Max(most, _watch.UnderWay);
        }
        Assert.True(most > 0);
    }

    [Fact]
    public void ADemolishedFirm_AnotherOne_AndAnotherCity()
    {
        var w = Town();
        var firms = Firms(w).Take(2).ToArray();
        Look(w, firms[0].Id);
        Assert.Equal(firms[0].Id, _watch.Centre);
        Look(w, firms[1].Id);
        Assert.Equal(firms[1].Id, _watch.Centre);
        Assert.True(w.Bulldoze(firms[1].Cell, firms[1].Cell));
        Look(w, firms[1].Id);
        Assert.Equal((CommuteWatch.Nobody, 0, 0), (_watch.Centre, _watch.Stretches.Count, _watch.ByMode.Sum()));
        Look(w, w.Buildings.First(b => b is { Kind: BuildingKind.BusDepot })!.Id);
        Assert.Equal(CommuteWatch.Nobody, _watch.Centre);
        Look(Town(), firms[0].Id);
        Assert.Equal(firms[0].Occupants, _watch.ByMode.Sum() + _watch.Unreachable);
    }

    [Fact]
    public void ARoadThatGoes_TakesItsWaysAlong()
    {
        var w = Town();
        int FromHomes(int firm) => Enumerable.Range(0, w.People.Capacity).Count(r => w.People.Alive[r] && w.People.Job[r] == firm && w.People.Home[r] >= 0);
        var firm = Firms(w).Where(b => b.Cell.X > 58).MaxBy(b => FromHomes(b.Id))!;
        _watch.Follow(w, firm.Id);
        Assert.Equal(0, _watch.Unreachable);
        // between the homes and the factories, where only the metro is left
        Assert.True(w.Bulldoze(new(55, Y), new(55, Y)));
        Assert.True(w.Bulldoze(new(55, Y - 3), new(55, Y - 3)));
        _watch.Follow(w, firm.Id);
        Assert.Equal(firm.Occupants, _watch.ByMode.Sum() + _watch.Unreachable);
        Assert.Equal(0, _watch.ByMode[(int)ShopMode.Bus]);
        // nobody drives where no road leads, however they last came
        for (var r = 0; r < w.People.Capacity; r++)
            if (w.People.Alive[r] && w.People.Job[r] == firm.Id && w.People.Home[r] >= 0) w.People.WorkRide[r] = ShopMode.Car;
        var fromHomes = FromHomes(firm.Id);
        Assert.True(fromHomes > 0);
        _watch.Follow(w, -1);
        _watch.Follow(w, firm.Id);
        Assert.True(_watch.ByMode[(int)ShopMode.Car] <= firm.Occupants - fromHomes);
        w.DeleteMetroLine(w.Metro.Lines[0].Id);
        _watch.Follow(w, firm.Id);
        Assert.True(_watch.Unreachable >= fromHomes);
        Assert.Equal(firm.Occupants, _watch.ByMode.Sum() + _watch.Unreachable);
    }

    [Fact]
    public void AHomePulledDown_IsForgottenAtOnce()
    {
        var w = Town();
        var firm = Firms(w).First(b => { _watch.Follow(w, b.Id); return _watch.Ends.Count > 1; });
        var home = w.Buildings[_watch.Ends.First()]!;
        var before = firm.Occupants;
        Assert.True(w.Bulldoze(home.Cell, home.Cell));
        _watch.Follow(w, firm.Id);
        Assert.True(firm.Occupants < before);
        Assert.DoesNotContain(home.Id, _watch.Ends);
        Assert.Equal(firm.Occupants, _watch.ByMode.Sum() + _watch.Unreachable);
    }

    [Fact]
    public void WhoeverIsNotFollowed_WalksOnMeanwhile()
    {
        var w = Town();
        List<StreetLife.Walker> walking = [];
        Assert.True(w.RunUntil(() =>
        {
            w.SnapshotVehicles(_cars);
            _life.Update(w, _cars, _seen, 0, 0, 1e6f, int.MaxValue, unhurried: true);
            walking = [.. _life.Walkers.Where(p => p is { Lost: false, Path: not null } && p.Due - w.Clock.PhysicsSeconds > 60)];
            return walking.Count > 0;
        }, 6 * Hour));
        var gone = walking.Select(p => p.Gone).ToArray();
        for (var i = 0; i < 150; i++)
        {
            w.Step();
            _life.Update(w, _cars, _seen, 0, 0, 0, 0, unhurried: true, only: new HashSet<int>());
            Assert.Empty(_seen);
        }
        Assert.Contains(walking.Zip(gone), p => p.First.Gone > p.Second + 5);
    }

    [Fact]
    public void TheCityIsTheSame_WatchedOrNot()
    {
        SimWorld seen = Town(), alone = Town();
        var firms = Firms(seen).Select(b => b.Id).ToArray();
        for (var i = 0; i < 6 * Hour; i++)
        {
            seen.Step();
            alone.Step();
            if (i % 40 == 0) Look(seen, firms[i / 40 % firms.Length]);
        }
        Assert.Equal(alone.PeopleInCars, seen.PeopleInCars);
        Assert.Equal(alone.Budget.Money, seen.Budget.Money);
        for (var r = 0; r < alone.People.Capacity; r++)
            Assert.Equal((alone.People.State[r], alone.People.Ride[r], alone.People.LastCommute[r]), (seen.People.State[r], seen.People.Ride[r], seen.People.LastCommute[r]));
        var (a, b) = (new List<VehicleView>(), new List<VehicleView>());
        alone.SnapshotVehicles(a);
        seen.SnapshotVehicles(b);
        Assert.Equal(a.Select(v => (v.X, v.Z, v.Seed)), b.Select(v => (v.X, v.Z, v.Seed)));
    }
}
