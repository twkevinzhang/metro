namespace OpenCity.Sim.Tests.City;

/// <summary>Homes with work round the corner: people walk there, and nothing drives because of them.</summary>
public class WalkToWorkTests
{
    private static int Y => MallTown.Y;

    /// <summary>One home and one factory so many cells apart, on the eve of a working day, with people of their own.</summary>
    private static (SimWorld W, Building Home, Building Firm, int[] Staff) Town(int apart, int staff = 8)
    {
        var w = MallTown.Create(homes: 2, factories: 2);
        var home = MallTown.Grow(w, new(50, Y - 1), ZoneType.Residential, 2);
        var firm = MallTown.Grow(w, new(50 + apart, Y - 1), ZoneType.Industrial, 2);
        var people = Enumerable.Range(0, staff).Select(_ => w.NewResident(home.Id, firm.Id)).ToArray();
        return (w, home, firm, people);
    }

    /// <summary>Steps until everybody has been to work, and tells how each of them went.</summary>
    private static Dictionary<int, ShopMode> Mornings(SimWorld w, int[] staff)
    {
        var went = new Dictionary<int, ShopMode>();
        for (var i = 0; i < MallTown.Day && went.Count < staff.Length; i++)
        {
            w.Step();
            foreach (var r in staff)
                if (w.People.State[r] == ResidentState.Work) went.TryAdd(r, w.People.Ride[r]);
        }
        Assert.Equal(staff.Length, went.Count);
        return went;
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(9, false)]
    public void NextDoorTheyWalk_NineCellsAwayNobodyDoes(int apart, bool walks)
    {
        var (w, _, firm, staff) = Town(apart);
        var went = Mornings(w, staff);
        Assert.Equal(walks, went.Values.All(m => m == ShopMode.Walk));
        Assert.Equal(walks, went.Values.Any(m => m == ShopMode.Walk));
        // others from round the corner may have found work here as well
        Assert.InRange(firm.CameBy[(int)ShopMode.Walk] + firm.CameByYesterday[(int)ShopMode.Walk], walks ? staff.Length : 0, walks ? firm.Occupants : 0);
        if (!walks) return;
        // one cell and the way from door to pavement, at 1.4 metres a second, on the clock of the city
        var minutes = Grid.CellMeters / 1.4f * (float)SimClock.CalendarPerPhysics / 60;
        Assert.All(staff, r => Assert.InRange(w.People.LastCommute[r], minutes, minutes * 1.8f));
        Assert.All(staff, r => Assert.False(w.People.Drives[r]));
        // home on foot as well
        for (var i = 0; i < MallTown.Day && staff.Any(r => w.People.State[r] == ResidentState.Work); i++)
        {
            w.Step();
            foreach (var r in staff)
                if (w.People.State[r] == ResidentState.ToHome) Assert.Equal(ShopMode.Walk, w.People.Ride[r]);
        }
    }

    [Fact]
    public void LeapingOrNot_TheyChooseTheSame()
    {
        var (slow, _, near, staff) = Town(5);
        var (fast, _, nearToo, same) = Town(5);
        // so far away they walk only when they cannot park: there is a space for the first car alone
        slow.FillSpaces(near, but: 1);
        fast.FillSpaces(nearToo, but: 1);
        fast.BeginLeap();
        Dictionary<int, ShopMode> a = Mornings(slow, staff), b = Mornings(fast, same);
        Assert.Equal(staff, same);
        Assert.All(staff, r => Assert.Equal(a[r], b[r]));
        Assert.Contains(ShopMode.Walk, a.Values);
        Assert.Contains(ShopMode.Car, a.Values);
    }

    [Fact]
    public void WhereNoStreetJoinsThem_NobodyWalks()
    {
        var (w, home, firm, staff) = Town(4);
        Assert.True(w.Bulldoze(new(52, Y), new(52, Y)));
        for (var i = 0; i < MallTown.Day; i++)
        {
            w.Step();
            Assert.DoesNotContain(staff, r => w.People.Alive[r] && w.People.Home[r] == home.Id && w.People.Job[r] == firm.Id && w.People.Ride[r] == ShopMode.Walk);
        }
    }

    /// <summary>Until somebody is halfway to work on foot.</summary>
    private static int OnTheWay(SimWorld w, int[] staff)
    {
        for (var i = 0; i < MallTown.Day; i++)
        {
            w.Step();
            foreach (var r in staff)
                if (w.People.State[r] == ResidentState.ToWork && w.People.Ride[r] == ShopMode.Walk) return r;
        }
        throw new InvalidOperationException("nobody walked");
    }

    [Fact]
    public void WorkOrHomeGoneMeanwhile_DoesNoHarm()
    {
        foreach (var atHome in new[] { false, true })
        {
            var (w, home, firm, staff) = Town(3);
            var r = OnTheWay(w, staff);
            var token = w.People.Token(r);
            var lot = atHome ? home.Cell : firm.Cell;
            Assert.True(w.Bulldoze(lot, lot));
            for (var i = 0; i < 3000; i++) w.Step();
            Assert.Equal(!atHome, w.People.TryResolve(token, out _));
            if (!atHome) Assert.NotEqual(ResidentState.ToWork, w.People.State[r]);
        }
    }

    [Fact]
    public void SavedOnTheWay_TheySetOutAgainFromHome()
    {
        var (w, home, firm, staff) = Town(3);
        var r = OnTheWay(w, staff);
        var on = Enumerable.Range(0, w.People.Capacity).Count(r => w.People.Alive[r] && w.People.State[r] == ResidentState.ToWork);
        Assert.True(on > 0);
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        s.Position = 0;
        var loaded = SaveGame.Load(s);
        Assert.DoesNotContain(Enumerable.Range(0, loaded.People.Capacity), r => loaded.People.Alive[r] && loaded.People.State[r] == ResidentState.ToWork);
        Assert.Equal(w.People.AliveCount, loaded.People.AliveCount);
        // whoever is hired later has a first day of their own
        var staffed = Enumerable.Range(0, loaded.People.Capacity).Where(k => loaded.People.Alive[k] && loaded.People.Job[k] == firm.Id && loaded.People.Home[k] == home.Id).Select(k => (Slot: k, Token: loaded.People.Token(k))).ToList();
        Assert.True(staffed.Count >= staff.Length);
        // by the hour they set out at the next day at the latest
        var there = new HashSet<int>();
        for (var i = 0; i < MallTown.Day * 25 / 24; i++)
        {
            loaded.Step();
            for (var k = 0; k < loaded.People.Capacity; k++)
                if (loaded.People.Alive[k] && loaded.People.Job[k] == firm.Id && loaded.People.State[k] == ResidentState.Work && loaded.People.Ride[k] == ShopMode.Walk) there.Add(k);
        }
        Assert.All(staffed, p => Assert.True(!loaded.People.TryResolve(p.Token, out _) || loaded.People.Job[p.Slot] != firm.Id || there.Contains(p.Slot)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void TheyAreSeenOnTheStreet_FromDoorToDoor(int apart)
    {
        var (w, home, firm, staff) = Town(apart);
        w.FillSpaces(firm); // from further than next door they would rather drive
        var r = OnTheWay(w, staff);
        for (var i = 0; i < 12; i++) w.Step();
        var life = new StreetLife();
        var seen = new List<WalkerView>();
        life.Update(w, [], seen, 0, 0, 1e6f, int.MaxValue, unhurried: true);
        var p = Assert.Single(life.Walkers, p => p.Resident == r);
        Assert.Equal((home.Id, firm.Id), (w.BuildingAt[Grid.Neighbor(p.From.Cell, p.From.Side)], w.BuildingAt[Grid.Neighbor(p.To.Cell, p.To.Side)]));
        Assert.Contains(seen, v => v.Look == r);
    }
}
