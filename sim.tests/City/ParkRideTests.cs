namespace OpenCity.Sim.Tests.City;

/// <summary>Staff who leave the car at a car park out of town and go on by train or bus.</summary>
public class ParkRideTests
{
    private const int Day = MallTown.Day;
    private static readonly int Y = MallTown.Y;
    private static readonly Int2 Out = new(62, Y - 2);

    public enum Ride { None, Metro, Bus }

    private sealed record Works(SimWorld W, Building Home, Building Firm, Building? Lot, int[] Staff)
    {
        public int Taken => W.ParkingOf(Firm.Id).Taken;
        public int TakenOut => Lot is null ? 0 : W.ParkingOf(Lot.Id).Taken;
        public IEnumerable<int> In(ResidentState state) => Staff.Where(r => W.People.Alive[r] && W.People.State[r] == state);
        public int SpaceOf(int r) => W.Parks.PlaceOf(W.People.Token(r));
        public bool Settled => !In(ResidentState.ToWork).Any() && !In(ResidentState.ToHome).Any();
        public int[] Riders => [.. Staff.Where(r => W.People.WorkRide[r] == ShopMode.ParkRide)];
        /// <summary>Nobody has left a car anywhere, and nobody is still on the way.</summary>
        public void AllHome()
        {
            Assert.Equal((0, 0), (Taken, TakenOut));
            Assert.All(Staff, r => Assert.Equal((ResidentState.Home, -1), (W.People.State[r], SpaceOf(r))));
            Assert.Equal(0, W.WalkingToCars);
        }
    }

    private static SimWorld Street()
    {
        var w = SimWorld.CreateNew(7);
        Array.Clear(w.Water);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(120, Y), 4);
        foreach (var (x, kind) in new[] { (100, BuildingKind.PowerPlant), (102, BuildingKind.WaterPump), (104, BuildingKind.SewagePlant), (106, BuildingKind.GarbageDump) })
            Assert.True(w.PlaceUtility(new(x, Y + 1), kind));
        return w;
    }

    private static void Lay(SimWorld w, Ride ride, int near = 64, int far = 82)
    {
        if (ride == Ride.Metro)
        {
            Int2 a = new(near, Y - 1), b = new(far, Y - 1);
            Assert.True(w.PlaceStation(a) && w.PlaceStation(b) && w.CreateMetroLine([a, b], false));
        }
        if (ride != Ride.Bus) return;
        Int2 c = new(near, Y), d = new(far, Y);
        Assert.True(w.PlaceUtility(new(110, Y + 1), BuildingKind.BusDepot) && w.ToggleBusStop(c) && w.ToggleBusStop(d) && w.CreateBusLine([c, d], false));
        w.SetLineBuses(w.Buses.Lines[0].Id, 12);
    }

    /// <summary>A home, a car park twelve cells on by a stop, and a firm eighteen cells beyond: nobody walks from any to the next. The firm has room for eighty people's cars.</summary>
    private static Works Town(Ride ride = Ride.Metro, int level = 3, Int2? lot = null, int near = 64)
    {
        var w = Street();
        var home = MallTown.Grow(w, new(50, Y - 1), ZoneType.Residential, 3);
        var firm = MallTown.Grow(w, new(80, Y - 1), ZoneType.Industrial, level);
        Assert.True(w.PlaceUtility(lot ?? Out, BuildingKind.CarPark));
        Lay(w, ride, near);
        var staff = Enumerable.Range(0, firm.Capacity).Select(_ => w.NewResident(home.Id, firm.Id)).ToArray();
        while (home.Occupants < home.Capacity) w.NewResident(home.Id, Residents.None, worker: false);
        return new(w, home, firm, w.BuildingOn(lot ?? Out), staff);
    }

    private static void Until(Works t, int hour, Action? each = null)
    {
        for (var i = 0; t.W.Clock.HourOfDay < hour || !t.Settled; i++)
        {
            Assert.True(i < Day, "still on the way");
            t.W.Step();
            if (i % 50 == 0) each?.Invoke();
        }
    }

    private static SetsOut ToWork(Works t, float remembered = 0) => new(t.Staff[0], t.W.People.Token(t.Staff[0]), t.Home.Id, t.Firm.Id, VehicleKinds.Car, true, false, remembered);

    // ---- to work and back ----

    [Theory]
    [InlineData(Ride.Metro, false)]
    [InlineData(Ride.Metro, true)]
    [InlineData(Ride.Bus, false)]
    [InlineData(Ride.Bus, true)]
    public void TheRestParkAndRide_AndRideBackToTheirCars(Ride ride, bool leaping)
    {
        var t = Town(ride);
        if (leaping) t.W.BeginLeap();
        Until(t, 9, () => Assert.True(t.TakenOut <= 80));
        Assert.Equal((120, 40), (t.In(ResidentState.Work).Count(), t.Riders.Length));
        Assert.All(t.Riders, r => Assert.Equal(t.Lot!.Id, t.SpaceOf(r)));
        Assert.InRange(t.TakenOut, 10, 40);
        Assert.Equal(40, t.Firm.CameBy[(int)ShopMode.ParkRide]);
        Assert.All(t.Riders, r => Assert.InRange(t.W.People.LastCommute[r], 5, 60));
        var cars = t.TakenOut;
        Until(t, 19);
        t.AllHome();
        while (t.W.Clock.Day == 0) t.W.Step();
        Assert.Equal((cars, cars), (t.W.ParkingOf(t.Lot!.Id).StoppedYesterday, t.W.ParkingOf(t.Lot.Id).RodeYesterday));
    }

    [Fact]
    public void ClearStreetsAndASpaceAtTheDoor_TheyDrive()
    {
        var t = Town(level: 2);
        Until(t, 9);
        Assert.Equal((40, 0), (t.In(ResidentState.Work).Count(), t.TakenOut));
        Assert.All(t.Staff, r => Assert.Equal(ShopMode.Car, t.W.People.WorkRide[r]));
    }

    [Theory]
    [InlineData(0, ShopMode.Car)]
    [InlineData(3000, ShopMode.ParkRide)]
    public void WhoeverWasStuckLastTime_ParksAndRides(float remembered, ShopMode way)
    {
        var t = Town(level: 2);
        Assert.Equal(way, t.W.Weigh(ToWork(t, remembered), t.W.Traffic.Paths, live: true).Trip.Mode);
        // and thinks better of it when that took even longer
        Assert.Equal(ShopMode.Car, t.W.Weigh(ToWork(t, remembered) with { RememberedParkRide = 9000 }, t.W.Traffic.Paths, live: true).Trip.Mode);
    }

    [Theory]
    [InlineData(Ride.None, 64)]
    [InlineData(Ride.Metro, 73)]
    public void ACarParkWithNoStopNear_IsLeftAlone(Ride ride, int near)
    {
        var t = Town(ride, near: near);
        Until(t, 9);
        Assert.Equal((80, 0, 0), (t.In(ResidentState.Work).Count(), t.TakenOut, t.Riders.Length));
    }

    [Fact]
    public void ACarParkInWalkOfTheFirm_IsWalkedFrom()
    {
        var t = Town(lot: new(76, Y - 2), near: 74);
        Until(t, 9);
        Assert.Equal((120, 0), (t.In(ResidentState.Work).Count(), t.Riders.Length));
        Assert.True(t.TakenOut >= 10);
    }

    [Fact]
    public void ThoseForTwoFirms_ShareACar()
    {
        var t = Town(level: 2);
        var other = MallTown.Grow(t.W, new(84, Y - 1), ZoneType.Industrial, 2);
        var more = Enumerable.Range(0, other.Capacity).Select(_ => t.W.NewResident(t.Home.Id, other.Id)).ToArray();
        t.W.FillSpaces(t.Firm);
        t.W.FillSpaces(other);
        int[] all = [.. t.Staff, .. more];
        var shared = false;
        for (var i = 0; t.W.Clock.HourOfDay < 11; i++)
        {
            t.W.Step();
            if (i % 50 == 0) shared |= all.Where(r => t.SpaceOf(r) == t.Lot!.Id).GroupBy(r => t.W.Parks.CarOf(t.W.People.Token(r))).Any(car => car.Select(r => t.W.People.Job[r]).Distinct().Count() == 2);
        }
        Assert.True(shared);
        Assert.All(all, r => Assert.Equal((ResidentState.Work, ShopMode.ParkRide), (t.W.People.State[r], t.W.People.WorkRide[r])));
    }

    // ---- when things change meanwhile ----

    public enum What { CarPark, Line, Station }
    public enum When { Driving, Waiting, Riding, Working, RidingBack }

    [Theory]
    [MemberData(nameof(Gone))]
    public void AnythingGoneMeanwhile_LeavesNobodyHanging(What what, When when)
    {
        var t = Town();
        var riders = new List<RiderAt>();
        bool Now()
        {
            riders.Clear();
            t.W.Transit.Riders(riders);
            var morning = t.W.Clock.HourOfDay < 12;
            return when switch
            {
                When.Driving => t.TakenOut >= 3 && riders.Count == 0,
                When.Waiting => riders.Any(r => r.Stop >= 0),
                When.Riding => riders.Any(r => r.Vehicle >= 0),
                When.Working => !morning && t.TakenOut > 0,
                _ => !morning && riders.Any(r => r.Vehicle >= 0),
            };
        }
        Assert.True(t.W.RunUntil(Now, Day));
        switch (what)
        {
            case What.CarPark: Assert.True(t.W.Bulldoze(t.Lot!.Cell, t.Lot.Cell)); break;
            case What.Line: t.W.DeleteMetroLine(t.W.Metro.Lines[0].Id); break;
            default: Assert.True(t.W.Bulldoze(new(82, Y - 1), new(82, Y - 1))); break;
        }
        if (t.W.Clock.HourOfDay < 12) Until(t, 10);
        Until(t, 20);
        t.AllHome();
        // and the next day goes its way
        while (t.W.Clock.Day == 0) t.W.Step();
        Until(t, 20);
        t.AllHome();
    }

    public static TheoryData<What, When> Gone()
    {
        var all = new TheoryData<What, When>();
        foreach (var what in Enum.GetValues<What>())
            foreach (var when in Enum.GetValues<When>()) all.Add(what, when);
        return all;
    }

    /// <summary>Somebody waits by the car park for a train that never comes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheFirstTrainNeverComes_TheyGoBackForTheCar(bool room)
    {
        var t = Town(level: 2);
        t.W.FillSpaces(t.Firm);
        var who = t.Staff[0];
        var token = t.W.People.Token(who);
        var riders = new List<RiderAt>();
        Assert.True(t.W.RunUntil(() =>
        {
            riders.Clear();
            t.W.Transit.Riders(riders);
            return riders.Any(r => r.Token == token && r.Stop >= 0);
        }, Day));
        if (room) t.W.Parks.Close(t.Firm.Id);
        t.W.TellOfTransit(new Stranded(token, t.W.BuildingOn(new(64, Y - 1))!.AccessCell, t.Firm.AccessCell, t.W.Clock.PhysicsSeconds - 200));
        // still theirs until they are back at it
        Assert.Equal(t.Lot!.Id, t.SpaceOf(who));
        Assert.True(t.W.RunUntil(() => t.W.People.State[who] is ResidentState.Work or ResidentState.Home, Day / 6));
        if (room) Assert.Equal((ResidentState.Work, ShopMode.Car, t.Firm.Id), (t.W.People.State[who], t.W.People.Ride[who], t.SpaceOf(who)));
        else
        {
            Assert.Equal((ResidentState.Home, -1), (t.W.People.State[who], t.SpaceOf(who)));
            Assert.Equal(1, t.W.People.FailDays[who]);
        }
        Until(t, 20);
        Assert.Equal((ResidentState.Home, -1, 0), (t.W.People.State[who], t.SpaceOf(who), t.TakenOut));
    }

    [Fact]
    public void WaitingTooLongInTheEvening_TheyGetHome_NotToTheCarPark()
    {
        var t = Town(level: 2);
        t.W.FillSpaces(t.Firm);
        var riders = new List<RiderAt>();
        Assert.True(t.W.RunUntil(() =>
        {
            riders.Clear();
            if (t.W.Clock.HourOfDay > 14) t.W.Transit.Riders(riders);
            return riders.Any(r => r.Stop >= 0);
        }, Day));
        var token = riders.First(r => r.Stop >= 0).Token;
        Assert.True(t.W.People.TryResolve(token, out var who));
        t.W.TellOfTransit(new Stranded(token, t.W.BuildingOn(new(82, Y - 1))!.AccessCell, t.Lot!.AccessCell, t.W.Clock.PhysicsSeconds - 200));
        Assert.Equal(-1, t.SpaceOf(who));
        List<CarRider> cars = [];
        t.W.InCars(cars);
        Assert.Contains(cars, c => c.Token == token);
        Assert.True(t.W.RunUntil(() => t.W.People.State[who] == ResidentState.Home, Day / 6));
        Until(t, 20);
        Assert.Equal(0, t.TakenOut);
    }

    [Fact]
    public void WhoeverLosesTheJobAtWork_FreesTheSpaceOnLeaving()
    {
        var t = Town(level: 2);
        t.W.FillSpaces(t.Firm);
        Until(t, 12);
        Assert.True(t.TakenOut > 0);
        Assert.True(t.W.Bulldoze(t.Firm.Cell, t.Firm.Cell));
        Assert.True(t.W.RunUntil(() => t.TakenOut == 0 && t.Settled, Day));
    }

    // ---- work ----

    [Theory]
    [InlineData(Ride.Metro, false, 120)]
    [InlineData(Ride.Metro, true, 80)] // yesterday it was full
    [InlineData(Ride.None, false, 80)]
    public void NoSpaceAtTheFirm_StillFindsStaff_WhoParkAndRide(Ride ride, bool full, int most)
    {
        var w = Street();
        var firm = MallTown.Grow(w, new(80, Y - 1), ZoneType.Industrial, 3);
        var home = MallTown.Grow(w, new(50, Y - 1), ZoneType.Residential, 3);
        Assert.True(w.PlaceUtility(Out, BuildingKind.CarPark));
        Lay(w, ride);
        if (full) w.Parks.RestoreDays(w.BuildingOn(Out)!.Id, new(0, 0, 0, 0, 80, 80, 80, 0));
        for (var i = 0; i < home.Capacity; i++) w.NewResident(home.Id, Residents.None);
        w.Prebuild(20);
        Assert.Equal(most, firm.Occupants);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThoseFromOutside_ParkAndRideToo(bool full)
    {
        var w = Street();
        var firm = MallTown.Grow(w, new(80, Y - 1), ZoneType.Industrial, 3);
        Assert.True(w.PlaceUtility(Out, BuildingKind.CarPark));
        Lay(w, Ride.Metro);
        w.Parks.RestoreDays(firm.Id, new(0, 0, 0, 0, 20, 20, 20, 0));
        if (full) w.Parks.RestoreDays(w.BuildingOn(Out)!.Id, new(0, 0, 0, 0, 80, 80, 80, 0));
        var way = w.AskAboutCommutes().ComesFromOutside(firm.Id);
        Assert.Equal(full ? null : ShopMode.ParkRide, way?.By);
        if (full) return;
        w.Prebuild(20);
        Assert.True(firm.Occupants > 0);
        w.FillSpaces(firm);
        w.RunTo(0, 11);
        var staff = Enumerable.Range(0, w.People.Capacity).Where(r => w.People.Alive[r] && w.People.Job[r] == firm.Id).ToList();
        Assert.Contains(staff, r => w.People.Home[r] == Residents.Outside && w.People.WorkRide[r] == ShopMode.ParkRide);
        w.RunTo(0, 23);
        Assert.Equal(0, w.ParkingOf(w.BuildingOn(Out)!.Id).Taken);
    }

    // ---- what the player sees ----

    [Fact]
    public void TheMap_CountsThemOnTheirOwn_AndFindsThemOnTheWay()
    {
        var t = Town();
        var watch = new CommuteWatch();
        var (cars, kinds) = (new List<VehicleView>(), new HashSet<CommuteMarkKind>());
        void Look()
        {
            watch.Follow(t.W, t.Firm.Id);
            t.W.SnapshotVehicles(cars);
            watch.Locate(t.W, cars, null);
            foreach (var m in watch.Marks)
            {
                Assert.NotEqual(ShopMode.ParkRide, m.Mode);
                kinds.Add(m.Kind);
            }
        }
        Until(t, 9, Look);
        t.W.RunTo(0, 12);
        Look();
        Assert.Equal((40, 120), (watch.ByMode[(int)ShopMode.ParkRide], watch.ByMode.Sum() + watch.Unreachable));
        Assert.Equal([ShopMode.Car, ShopMode.Metro, ShopMode.Walk], watch.Stretches.Select(s => s.Mode).Distinct().Order());
        Assert.Contains(CommuteMarkKind.Car, kinds);
        Assert.Contains(CommuteMarkKind.Station, kinds);
        Until(t, 20, Look);
        t.AllHome();
    }

    [Theory]
    [InlineData(Ride.Metro)]
    [InlineData(Ride.Bus)]
    public void ACarPark_KnowsItsStops(Ride ride)
    {
        var t = Town(ride);
        List<int> stations = [], stops = [];
        t.W.RidesBy(t.Lot!.Id, stations, stops);
        Assert.Equal(ride == Ride.Metro ? (1, 0) : (0, 1), (stations.Count, stops.Count));
        t.W.RidesAt(new(72, Y - 2), stations, stops);
        Assert.Equal((0, 0), (stations.Count, stops.Count));
        if (ride == Ride.Metro) t.W.DeleteMetroLine(t.W.Metro.Lines[0].Id);
        else t.W.DeleteBusLine(t.W.Buses.Lines[0].Id);
        t.W.RidesBy(t.Lot.Id, stations, stops);
        Assert.Equal((0, 0), (stations.Count, stops.Count));
    }

    // ---- saves ----

    [Theory]
    [InlineData(12)]
    [InlineData(17)]
    public void TheirCarsAreThereAfterLoading(int hour)
    {
        var t = Town();
        t.W.BeginLeap();
        t.W.RunTo(0, hour);
        using var file = new MemoryStream();
        SaveGame.Save(t.W, file);
        file.Position = 0;
        var copy = SaveGame.Load(file);
        var l = new Works(copy, copy.At(50), copy.At(80), copy.BuildingOn(Out), [.. Enumerable.Range(0, copy.People.Capacity).Where(r => copy.People.Alive[r] && copy.People.Worker[r])]);
        Assert.Equal((t.Riders.Length, t.Firm.CameBy[(int)ShopMode.ParkRide]), (l.Riders.Length, l.Firm.CameBy[(int)ShopMode.ParkRide]));
        Assert.Equal(40, l.Riders.Length);
        if (hour == 12) Assert.Equal((t.Taken, t.TakenOut), (l.Taken, l.TakenOut));
        copy.BeginLeap();
        copy.RunTo(0, 23);
        // those who were on the way home already start again from work, and only leave the next day
        if (hour == 12) l.AllHome();
        copy.RunTo(1, 1);
        Assert.True(copy.ParkingOf(l.Lot!.Id).RodeYesterday >= 10);
        copy.RunTo(1, 23);
        l.AllHome();
    }

    [Fact]
    public void TheRecords_KeepThemApartFromThoseWhoDrive()
    {
        var log = new TripLog();
        foreach (var way in Enum.GetValues<ShopMode>())
            foreach (var bad in new[] { false, true }) log.WentToWork(new((int)way, 1, 2, way, bad));
        var copy = new TripLog();
        copy.Restore(log.Capture());
        Assert.Equal(log.Work, copy.Work);

        PastDay Of(int riders)
        {
            var d = new PastDay { Day = riders };
            d.Trips.Laid[(int)TripView.Commute] = new([], [], [1, 2, 3, 4, riders]);
            return d;
        }
        var saved = PastDay.Capture([Of(5), Of(6)])!;
        List<PastDay> days = [];
        PastDay.Restore(saved, days);
        Assert.Equal([[1, 2, 3, 4, 5], [1, 2, 3, 4, 6]], days.Select(d => d.Trips.Ways(TripView.Commute).ByMode));
        Assert.Equal([0, 0, 0, 0, 0], TripWays.None.ByMode);
    }
}
