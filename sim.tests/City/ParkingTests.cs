namespace OpenCity.Sim.Tests.City;

/// <summary>A city where whoever drives somewhere needs a space for the car there.</summary>
public class ParkingTests
{
    private const int Day = MallTown.Day;
    private static readonly int Y = MallTown.Y;
    private static readonly Int2 Beside = new(76, Y - 2);

    private sealed record Works(SimWorld W, Building Home, Building Firm, int[] Staff)
    {
        public Building? Lot => W.Buildings.Find(b => b is { Kind: BuildingKind.CarPark or BuildingKind.ParkingGarage });
        public int Taken => W.ParkingOf(Firm.Id).Taken;
        public int TakenBeside => Lot is { } lot ? W.ParkingOf(lot.Id).Taken : 0;
        public IEnumerable<int> In(ResidentState state) => Staff.Where(r => W.People.Alive[r] && W.People.State[r] == state);
        public int SpaceOf(int r) => W.Parks.PlaceOf(W.People.Token(r));
        public bool Settled => !In(ResidentState.ToWork).Any() && !In(ResidentState.ToHome).Any();
    }

    private static SimWorld Street()
    {
        var w = SimWorld.CreateNew(7);
        Array.Clear(w.Water);
        w.RequireParking(true);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(120, Y), 4);
        foreach (var (x, kind) in new[] { (100, BuildingKind.PowerPlant), (102, BuildingKind.WaterPump), (104, BuildingKind.SewagePlant), (106, BuildingKind.GarbageDump) })
            Assert.True(w.PlaceUtility(new(x, Y + 1), kind));
        return w;
    }

    /// <summary>One home and one factory thirty cells apart, both full, so that nobody else comes or finds work: a level 3 one has 120 staff.</summary>
    private static Works Town(int level = 3, bool carPark = false, bool metro = false)
    {
        var w = Street();
        var home = MallTown.Grow(w, new(50, Y - 1), ZoneType.Residential, 3);
        var firm = MallTown.Grow(w, new(80, Y - 1), ZoneType.Industrial, level);
        if (carPark) Assert.True(w.PlaceUtility(Beside, BuildingKind.CarPark));
        if (metro)
        {
            Int2 a = new(48, Y - 1), b = new(82, Y - 1);
            Assert.True(w.PlaceStation(a) && w.PlaceStation(b) && w.CreateMetroLine([a, b], false));
        }
        var staff = Enumerable.Range(0, firm.Capacity).Select(_ => w.NewResident(home.Id, firm.Id)).ToArray();
        while (home.Occupants < home.Capacity) w.NewResident(home.Id, Residents.None, worker: false);
        return new(w, home, firm, staff);
    }

    /// <summary>Until everybody who works that day is at work or has stayed at home.</summary>
    private static void Morning(Works t, Action? each = null)
    {
        for (var i = 0; t.W.Clock.HourOfDay < 9 || !t.Settled; i++)
        {
            Assert.True(i < Day / 2, "still on the way");
            t.W.Step();
            if (i % 50 == 0) each?.Invoke();
        }
    }

    private static void Evening(Works t, Action? each = null)
    {
        for (var i = 0; t.W.Clock.HourOfDay < 19 || !t.Settled; i++)
        {
            Assert.True(i < Day, "still on the way");
            t.W.Step();
            if (i % 50 == 0) each?.Invoke();
        }
    }

    // ---- to work and back ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwentyCarsNeedNoCarPark(bool leaping)
    {
        var t = Town(level: 2);
        if (leaping) t.W.BeginLeap();
        Morning(t);
        Assert.Equal(40, t.In(ResidentState.Work).Count());
        Assert.All(t.Staff, r => Assert.Equal((ShopMode.Car, t.Firm.Id), (t.W.People.Ride[r], t.SpaceOf(r))));
        Assert.InRange(t.Taken, 10, 20);
        Evening(t);
        Assert.Equal((0, 40), (t.Taken, t.In(ResidentState.Home).Count()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRestParkAndWalk(bool leaping)
    {
        var t = Town(carPark: true);
        if (leaping) t.W.BeginLeap();
        var walkers = 0;
        void Look()
        {
            Assert.True(t.Taken <= 20 && t.TakenBeside <= 80);
            var onFoot = new List<OnFoot>();
            t.W.OnFoot(onFoot);
            walkers = Math.Max(walkers, onFoot.Count);
        }
        Morning(t, Look);
        Assert.Equal(120, t.In(ResidentState.Work).Count());
        var beside = t.Staff.Where(r => t.SpaceOf(r) == t.Lot!.Id).ToList();
        Assert.True(beside.Count > 0 && t.Taken == 20 && walkers > 0);
        Assert.Equal(120, beside.Count + t.Staff.Count(r => t.SpaceOf(r) == t.Firm.Id));
        // three cells and the way across the pavement take two game minutes at the very least
        Assert.True(beside.Average(r => t.W.People.LastCommute[r]) > t.Staff.Except(beside).Average(r => t.W.People.LastCommute[r]) + 2);
        Evening(t, Look);
        Assert.Equal((0, 0, 120), (t.Taken, t.TakenBeside, t.In(ResidentState.Home).Count()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoSpaceAndNoRide_TheyStayHome(bool leaping)
    {
        var t = Town();
        if (leaping) t.W.BeginLeap();
        Morning(t);
        var stayed = t.In(ResidentState.Home).ToList();
        Assert.NotEmpty(stayed);
        Assert.Equal((20, 120), (t.Taken, stayed.Count + t.In(ResidentState.Work).Count()));
        Assert.InRange(t.Firm.ArrivalsToday, 1, 80);
        Evening(t, () => Assert.All(stayed, r => Assert.Equal(ResidentState.Home, t.W.People.State[r])));
        t.W.RunTo(1, 0);
        Assert.Equal((0, stayed.Count, 20), (t.Taken, t.W.ParkingOf(t.Firm.Id).MissedYesterday, t.W.ParkingOf(t.Firm.Id).PeakYesterday));
    }

    [Fact]
    public void NoSpace_TheyTakeTheTrain_AndTheTrainHome()
    {
        var t = Town(metro: true);
        Morning(t);
        Assert.Equal(120, t.In(ResidentState.Work).Count());
        var came = t.Staff.ToDictionary(r => r, r => t.W.People.Ride[r]);
        Assert.Contains(ShopMode.Metro, came.Values);
        Assert.All(came, c => Assert.Equal(c.Value == ShopMode.Car, t.SpaceOf(c.Key) == t.Firm.Id));
        Evening(t, () => Assert.All(t.In(ResidentState.ToHome), r => Assert.Equal(came[r], t.W.People.Ride[r])));
    }

    // ---- when things change meanwhile ----

    public enum Stage { Driving, Walking, Parked, WalkingBack }

    [Theory]
    [InlineData(Stage.Driving, false)]
    [InlineData(Stage.Driving, true)]
    [InlineData(Stage.Walking, false)]
    [InlineData(Stage.Parked, false)]
    [InlineData(Stage.Parked, true)]
    [InlineData(Stage.WalkingBack, false)]
    public void ACarParkGoneMeanwhile_LeavesNobodyHanging(Stage stage, bool moved)
    {
        var t = Town(carPark: true);
        var onFoot = new List<OnFoot>();
        bool Now()
        {
            onFoot.Clear();
            t.W.OnFoot(onFoot);
            return stage switch
            {
                Stage.Driving => t.TakenBeside >= 3 && onFoot.Count == 0,
                Stage.Walking => onFoot.Count > 0 && t.W.Clock.HourOfDay < 10,
                Stage.Parked => t.TakenBeside > 0 && t.W.Clock.HourOfDay >= 12,
                _ => onFoot.Count > 0 && t.W.Clock.HourOfDay >= 16,
            };
        }
        for (var i = 0; !Now(); i++)
        {
            Assert.True(i < Day);
            t.W.Step();
        }
        var lot = t.Lot!;
        if (moved) Assert.True(t.W.MoveBuilding(lot.Id, new(83, Y - 2)));
        else Assert.True(t.W.Bulldoze(lot.Cell, lot.Cell));
        Assert.Equal(0, t.TakenBeside);
        if (t.W.Clock.HourOfDay < 12) Morning(t);
        Evening(t);
        Assert.Equal((0, 0, 120), (t.Taken, t.TakenBeside, t.In(ResidentState.Home).Count()));
        Assert.DoesNotContain(t.Staff, r => t.SpaceOf(r) >= 0);
    }

    [Fact]
    public void ANewBuildingDoesNotInheritCars()
    {
        var t = Town(level: 2);
        t.W.BeginLeap();
        Morning(t);
        Assert.True(t.Taken > 0);
        Assert.True(t.W.Bulldoze(t.Firm.Cell, t.Firm.Cell));
        var next = MallTown.Grow(t.W, t.Firm.Cell, ZoneType.Industrial, 1);
        Assert.Equal(t.Firm.Id, next.Id);
        Assert.Equal(new ParkingReport(20, 0, 0, 0, 0), t.W.ParkingOf(next.Id));
    }

    [Fact]
    public void WhoeverLosesTheJobAtWork_FreesTheSpaceOnLeaving()
    {
        var t = Town(level: 2);
        t.W.BeginLeap();
        Morning(t);
        t.W.Life.LayOff(t.Firm.Id, keep: 0);
        Assert.True(t.Taken > 0);
        t.W.RunTo(0, 20);
        Assert.Equal(0, t.Taken);
    }

    // ---- the car park itself ----

    [Fact]
    public void ACarParkOpensOntoACornerOrAnEnd_ButNotOntoAJunction()
    {
        var w = Street();
        Assert.True(w.PlaceRoad(new(60, Y - 10), new(60, Y), 2));
        Assert.True(w.PlaceRoad(new(60, Y - 10), new(70, Y - 10), 2));
        Assert.Equal(Obstacle.None, w.WhyNoLot(new(62, Y - 2), BuildingKind.CarPark));
        // beyond the end of a street, at its corner, and where a straight stretch is to be had as well
        Assert.Equal((Obstacle.None, Grid.Index(70, Y - 10)), (w.WhyNoLot(new(71, Y - 10), BuildingKind.ParkingGarage), w.AccessFor(new(71, Y - 10), BuildingKind.ParkingGarage)));
        Assert.Equal((Obstacle.None, Grid.Index(60, Y - 10)), (w.WhyNoLot(new(59, Y - 12), BuildingKind.CarPark), w.AccessFor(new(59, Y - 12), BuildingKind.CarPark)));
        Assert.Equal(Grid.Index(61, Y - 10), w.AccessFor(new(60, Y - 12), BuildingKind.CarPark));
        // a one-way street that ends there lets nobody out again
        Assert.True(w.PlaceOneWay(new(67, Y - 10), new(70, Y - 10), false));
        Assert.Equal(Obstacle.DoorAtOneWayEnd, w.WhyNoLot(new(71, Y - 10), BuildingKind.CarPark));
        Assert.Equal(Obstacle.NoStreet, w.WhyNoLot(new(75, Y - 8), BuildingKind.CarPark));
    }

    [Fact]
    public void ACarParkFindsAnotherDoor_WhenItsStreetBecomesAJunction()
    {
        var w = Street();
        Assert.True(w.PlaceUtility(new(62, Y - 2), BuildingKind.CarPark));
        var lot = w.BuildingOn(new(62, Y - 2))!;
        Assert.Equal((Grid.Index(62, Y), 80), (lot.AccessCell, w.SpacesOf(lot.Id).All));
        Assert.True(w.LandLiftAt(new(61, Y - 2)) > 0);
        Assert.True(w.PlaceRoad(new(62, Y), new(62, Y + 6), 2));
        Assert.Equal(Grid.Index(63, Y), lot.AccessCell);
        Assert.True(w.PlaceRoad(new(63, Y), new(63, Y + 6), 2));
        Assert.Equal((-1, 0), (lot.AccessCell, w.SpacesOf(lot.Id).All));
        Assert.Equal(Obstacle.DoorAtJunction, w.WhyNoLot(lot.Cell, BuildingKind.CarPark, lot.Id));
        w.RecomputeCivic();
        Assert.Equal(0f, w.LandLiftAt(new(61, Y - 2)));
    }

    [Fact]
    public void CarParksCostTheSameInAnyCity()
    {
        Assert.Equal((8_000, 40L, 40L), (Specs.UtilityCost(BuildingKind.CarPark), Specs.UtilityUpkeep(BuildingKind.CarPark, 1), Specs.UtilityUpkeep(BuildingKind.CarPark, 5)));
        Assert.Equal((30_000, 150L, 150L), (Specs.UtilityCost(BuildingKind.ParkingGarage), Specs.UtilityUpkeep(BuildingKind.ParkingGarage, 1), Specs.UtilityUpkeep(BuildingKind.ParkingGarage, 5)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CarsPayAtCarParksOnly(bool leaping)
    {
        var t = Town(carPark: true);
        var w = t.W;
        if (leaping) w.BeginLeap();
        Morning(t);
        var beside = t.Staff.Count(r => t.SpaceOf(r) == t.Lot!.Id);
        var parked = t.TakenBeside;
        Assert.True(t.Taken > 0 && parked > 0 && beside > parked);
        for (var day = w.Clock.Day; w.Clock.Day == day;) w.Step();
        var cars = w.ParkingOf(t.Lot!.Id).StoppedYesterday;
        // one fee for everybody in a car
        Assert.Equal(parked, cars);
        Assert.Equal(3L * cars, w.Budget.LastParking);
        Assert.True(w.Budget.LastIncome >= w.Budget.LastParking);
        using var file = new MemoryStream();
        SaveGame.Save(w, file);
        file.Position = 0;
        Assert.Equal(w.Budget.LastParking, SaveGame.Load(file).Budget.LastParking);
        w.RequireParking(false);
        for (var day = w.Clock.Day; w.Clock.Day == day;) w.Step();
        Assert.Equal(0, w.Budget.LastParking);
    }

    [Fact]
    public void ACarThatLostItsSpace_IsGotIntoNoMore()
    {
        var w = Street();
        Assert.True(w.PlaceUtility(Beside, BuildingKind.CarPark));
        var lot = w.BuildingOn(Beside)!;
        var car = w.Parks.Take(lot.Id, staff: true);
        w.Parks.Board(car, 1);
        Assert.True(w.Parks.Holds(car, lot.Id));
        w.Parks.Leave(1);
        Assert.False(w.Parks.Holds(car, lot.Id));
        car = w.Parks.Take(lot.Id, staff: true);
        w.Parks.Board(car, 1);
        w.Parks.Close(lot.Id);
        Assert.False(w.Parks.Holds(car, lot.Id));
    }

    // ---- shops and parks ----

    /// <summary>All spaces of a building are taken by people who stay.</summary>
    private static void Fill(SimWorld w, int id)
    {
        while (w.Parks.Take(id, staff: false) >= 0) { }
    }

    [Fact]
    public void AFullMallSendsPeopleToTheNext_NeighboursWalk_AndItFillsAgain()
    {
        var w = MallTown.Create(malls: [(48, 3), (57, 3)]);
        w.RequireParking(true);
        w.BeginLeap();
        w.RunTo(1, 0);
        Assert.True(w.NeedsParking);
        Building full = w.At(48), next = w.At(57);
        w.RunTo(1, 9);
        w.Parks.Clear();
        Fill(w, full.Id);
        w.RunTo(1, 23);
        Assert.Equal(0, full.ArrivedBy[(int)ShopMode.Car]);
        Assert.True(full.ArrivedBy[(int)ShopMode.Walk] > 0, "those next door walk");
        Assert.True(next.ArrivedBy[(int)ShopMode.Car] > 0);
        w.RunTo(2, 0);
        Assert.True(w.ParkingOf(full.Id).MissedYesterday > 0, "the mall is told of those who went elsewhere");
        w.Parks.Clear();
        w.RunTo(2, 23);
        Assert.True(full.ArrivedBy[(int)ShopMode.Car] > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParkVisitorsWithoutASpaceStayAway(bool full)
    {
        var w = Street();
        MallTown.Grow(w, new(50, Y - 1), ZoneType.Residential, 3);
        w.NewResident(w.At(50).Id, Residents.None, worker: false);
        Assert.True(w.PlaceUtility(new(56, Y - 3), BuildingKind.AmusementPark));
        var park = w.BuildingOn(new(56, Y - 3))!;
        if (full) Fill(w, park.Id);
        int most = 0, out_ = 0;
        while (w.Clock.HourOfDay < 20)
        {
            w.Step();
            (most, out_) = (Math.Max(most, w.ParkingOf(park.Id).Taken), Math.Max(out_, w.VisitorCarsOut));
        }
        Assert.Equal(full, out_ == 0);
        if (full) return;
        Assert.InRange(most, 1, 20);
        w.RunTo(1, 0);
        Assert.Equal(0, w.ParkingOf(park.Id).Taken);
    }

    // ---- work ----

    [Theory]
    [InlineData(false, 80)]
    [InlineData(true, 120)]
    public void NoMoreAreHiredThanFitIn(bool carPark, int most)
    {
        var w = Street();
        var firm = MallTown.Grow(w, new(80, Y - 1), ZoneType.Industrial, 3);
        if (carPark) Assert.True(w.PlaceUtility(Beside, BuildingKind.CarPark));
        var home = MallTown.Grow(w, new(50, Y - 1), ZoneType.Residential, 3);
        for (var i = 0; i < home.Capacity; i++) w.NewResident(home.Id, Residents.None);
        w.Prebuild(20);
        Assert.Equal(most, firm.Occupants);
        // the player is told of the jobs that stay open
        Assert.Equal((carPark ? 0 : 40, carPark ? 0 : 10), (w.NobodyCanTake(firm.Id), w.SpacesShort(firm.Id)));
        Assert.Equal(carPark ? AdviceFact.Parked : AdviceFact.NoSpaces, w.AdviceFrom(Adviser.Parking).Fact);
    }

    [Fact]
    public void NoSpace_NobodyComesFromOutside_UnlessACoachBringsThem()
    {
        foreach (var coach in new[] { false, true })
        {
            var w = Street();
            if (coach) Assert.True(w.PlaceUtility(new(76, Y + 1), BuildingKind.CoachTerminal));
            var firm = MallTown.Grow(w, new(80, Y - 1), ZoneType.Industrial, 3);
            // yesterday every space was taken
            w.Parks.RestoreDays(firm.Id, new(0, 0, 0, 0, 20, 20, 20, 0));
            w.Prebuild(20);
            Assert.Equal(coach, firm.Occupants > 0);
        }
    }

    // ---- the switch, and saves ----

    [Fact]
    public void SwitchedOnAtNoon_StartsAtMidnight_AndOffAtOnce()
    {
        var t = Town(carPark: true);
        t.W.BeginLeap();
        t.W.RequireParking(false);
        t.W.RunTo(0, 12);
        t.W.RequireParking(true);
        Assert.Equal((true, false), (t.W.WantsParking, t.W.NeedsParking));
        Evening(t);
        t.W.RunTo(1, 0);
        Assert.True(t.W.NeedsParking);
        t.W.RunTo(1, 6);
        Morning(t);
        Assert.True(t.TakenBeside > 0);
        t.W.RequireParking(false);
        Assert.Equal((false, 0), (t.W.NeedsParking, t.TakenBeside));
        t.W.RunTo(1, 16);
        Evening(t);
        Assert.Equal(120, t.In(ResidentState.Home).Count());
    }

    [Theory]
    [InlineData(12)]
    [InlineData(17)]
    public void StaffFindTheirCarsAfterLoading(int hour)
    {
        var t = Town(carPark: true);
        t.W.BeginLeap();
        t.W.RunTo(0, hour);
        // at five some are home already; those on the way there start again from work
        var away = t.In(ResidentState.Work).Count() + t.In(ResidentState.ToHome).Count();
        using var file = new MemoryStream();
        SaveGame.Save(t.W, file);
        file.Position = 0;
        var copy = SaveGame.Load(file);
        var l = new Works(copy, copy.At(50), copy.At(80), [.. Enumerable.Range(0, copy.People.Capacity).Where(r => copy.People.Alive[r] && copy.People.Worker[r])]);
        Assert.Equal((true, true, away), (copy.NeedsParking, copy.WantsParking, l.In(ResidentState.Work).Count()));
        if (hour == 12) Assert.Equal((t.Taken, t.TakenBeside), (l.Taken, l.TakenBeside));
        else Assert.True(l.Taken + l.TakenBeside >= t.Taken + t.TakenBeside);
        Assert.InRange(l.Taken, 1, 20);
        copy.BeginLeap();
        copy.RunTo(1, 23);
        Assert.Equal((0, 0), (l.Taken, l.TakenBeside));
    }

    /// <summary>Or else every firm would seem near to them, and every one of them without a space: many would change jobs the moment a city is loaded.</summary>
    [Fact]
    public void WhatTheWayToWorkWasLike_IsKnownAfterLoading()
    {
        var t = Town(carPark: true);
        t.W.BeginLeap();
        t.W.RunTo(0, 23);
        using var file = new MemoryStream();
        SaveGame.Save(t.W, file);
        file.Position = 0;
        var copy = SaveGame.Load(file);
        static List<(float, ShopMode?, int)> Ways(SimWorld w) => [.. Enumerable.Range(0, w.People.Capacity).Where(r => w.People.Alive[r] && w.People.Worker[r])
            .Select(r => (MathF.Round(w.People.LastCommute[r], 1), w.People.WorkRide[r], w.UsualSpace(r)))];
        var before = Ways(t.W);
        Assert.Contains(before, o => o is (> 0, ShopMode.Car, >= 0));
        Assert.Equal(before, Ways(copy));
    }

    [Fact]
    public void OldSaves_NeedNoParking()
    {
        var w = SimWorld.CreateNew(7);
        Assert.Equal((false, false), (w.NeedsParking, w.WantsParking));
        using var file = new MemoryStream();
        SaveGame.Save(w, file);
        Assert.DoesNotContain("arking", System.Text.Encoding.UTF8.GetString(file.ToArray()));
        file.Position = 0;
        Assert.False(SaveGame.Load(file).NeedsParking);
    }

    // ---- the money for it ----

    /// <summary>Whoever finds a space at the door only pays for fuel; the others pay for the space too.</summary>
    [Fact]
    public void TheFeeCounts_OnlyWhereItIsPaid()
    {
        var t = Town(carPark: true);
        SetsOut who = new(t.Staff[0], t.W.People.Token(t.Staff[0]), t.Home.Id, t.Firm.Id, VehicleKinds.Commuter, true, false, 0);
        float Money() => t.W.Weigh(who, t.W.Traffic.Paths, live: true).Trip.Money;
        Assert.True(Money() > 0);
        t.W.Tuning.FuelPerMinute = 0;
        Assert.Equal(0, Money());
        // twenty cars fill the firm's own spaces
        for (var car = 0; car < 20; car++) t.W.Parks.Restore(1000 + car, t.Firm.Id, true, t.W.People.Token(t.Staff[20 + car]));
        Assert.Equal(15, Money(), 2); // a minute and a half for half the fee
        t.W.Tuning.MinutesPerDollar = 0;
        Assert.Equal(0, Money());
    }
}
