namespace OpenCity.Sim.Tests;

public class TripChooserTests
{
    private const float None = float.PositiveInfinity;
    private static readonly RidePlan Line = new(1, 2, 3, 4, 5, 6), OtherLine = new(6, 5, 4, 3, 2, 1);
    private static readonly int Here = Grid.Index(50, 50);

    private static RideQuote Rides(float metro = None, float bus = None, float both = None) => new(metro, Line, bus, Line, both, Line);
    private static TripChoice Choose(RideQuote rides, float drive, int cells = 12, bool carFree = false) =>
        TripChooser.Choose(rides, Here, Here + cells, carFree, drive, TripChooser.ParkingSeconds);

    [Theory]
    [InlineData(12, false, ShopMode.Car)]
    [InlineData(12, true, ShopMode.Metro)]
    [InlineData(20, false, ShopMode.Metro)]
    [InlineData(20, true, ShopMode.Metro)]
    public void DriversGiveATrainMoreTime_OnlyOnLongTrips(int cells, bool carFree, ShopMode expected) =>
        Assert.Equal(expected, Choose(Rides(metro: 380), drive: 300, cells, carFree).Mode);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(12, 0)]
    [InlineData(13, 10)]
    [InlineData(21, 90)]
    [InlineData(80, 90)]
    public void DriverSlack_GrowsWithTheTripUpToALimit(int cells, float seconds) => Assert.Equal(seconds, TripChooser.DriverSlack(cells));

    [Theory]
    [InlineData(839, ShopMode.Metro)]
    [InlineData(840, ShopMode.Car)]
    public void PeopleWithoutACar_PutUpWithTwiceTheDriveAndTwoMinutes(float metro, ShopMode expected) =>
        Assert.Equal(expected, Choose(Rides(metro), drive: 300, carFree: true).Mode);

    [Fact] public void ABus_GetsNoExtraTimeFromDrivers()
    {
        Assert.Equal(ShopMode.Car, Choose(Rides(bus: 380), drive: 300, cells: 20).Mode);
        Assert.Equal(ShopMode.Bus, Choose(Rides(bus: 359), drive: 300, cells: 20).Mode);
    }

    [Fact] public void BusAndMetroAlike_TakesTheBus() => Assert.Equal(ShopMode.Bus, Choose(Rides(metro: 200, bus: 200), drive: 300).Mode);

    [Fact] public void BusAndMetroTogether_HasToBeatEitherAlone()
    {
        var o = new RideQuote(200, Line, 210, Line, 190, OtherLine);
        Assert.Equal(new TripChoice(ShopMode.Metro, 190, OtherLine), Choose(o, drive: 300));
        Assert.Equal(new TripChoice(ShopMode.Metro, 200, Line), Choose(o with { Both = 200 }, drive: 300));
    }

    [Fact] public void ACarTrip_IncludesParking() => Assert.Equal(new TripChoice(ShopMode.Car, 360), Choose(Rides(), drive: 300));

    [Fact] public void NoWayAtAll_IsAnEndlessCarTrip() => Assert.Equal(new TripChoice(ShopMode.Car, None), Choose(Rides(), drive: None, carFree: true));

    [Fact] public void NoStreetAtOneEnd_StillRides() =>
        Assert.Equal(ShopMode.Metro, TripChooser.Choose(Rides(metro: 5000), -1, Here, false, None, TripChooser.ParkingSeconds).Mode);

    // ---- on foot ----

    private static ShopMode OnFoot(float walk, RideQuote rides, float drive, bool carFree = false) =>
        TripChooser.Choose(rides, Here, Here + 5, carFree, drive, TripChooser.ParkingSeconds, walk).Mode;

    [Theory]
    [InlineData(99, ShopMode.Walk)]
    [InlineData(100, ShopMode.Car)] // no quicker than the car
    public void DriversWalk_OnlyWhenItBeatsTheCar(float walk, ShopMode expected) => Assert.Equal(expected, OnFoot(walk, Rides(), drive: 40));

    [Fact] public void ARideThatIsAsQuick_IsTaken()
    {
        Assert.Equal(ShopMode.Bus, OnFoot(80, Rides(bus: 80), drive: 40));
        Assert.Equal(ShopMode.Metro, OnFoot(80, Rides(metro: 80), drive: 40, carFree: true));
        Assert.Equal(ShopMode.Walk, OnFoot(79, Rides(metro: 80, bus: 80, both: 80), drive: 40));
    }

    [Theory]
    [InlineData(319, ShopMode.Walk)]
    [InlineData(320, ShopMode.Car)]
    public void PeopleWithoutACar_WalkAsLongAsTheyWouldRide(float walk, ShopMode expected) => Assert.Equal(expected, OnFoot(walk, Rides(), drive: 40, carFree: true));

    [Fact] public void NoRoadForACar_StillWalks() => Assert.Equal(new TripChoice(ShopMode.Walk, 50), TripChooser.Choose(Rides(), Here, Here, false, None, TripChooser.ParkingSeconds, 50));

    // ---- money ----

    private static readonly TripPrices Usual = TripPrices.Of(TripPrices.MinutesPerDollar, TripPrices.FuelPerMinute);

    /// <summary>Fifteen minutes at the wheel burn $3, as much as the metro asks and worth three minutes; the car also takes six to park.</summary>
    [Theory]
    [InlineData(209, 0, ShopMode.Metro)]
    [InlineData(211, 0, ShopMode.Car)]
    [InlineData(224, 1.5f, ShopMode.Metro)] // half the fee is worth a minute and a half more
    [InlineData(226, 1.5f, ShopMode.Car)]
    public void MoneyCounts_ForTheCarAndForTheRide(float metro, float fee, ShopMode expected)
    {
        var choice = TripChooser.Choose(Rides(metro) with { MetroFares = 3 }, Here, Here, false, 150, TripChooser.ParkingSeconds, prices: Usual, fee: fee);
        Assert.Equal(expected, choice.Mode);
        Assert.Equal(expected == ShopMode.Metro ? (metro, 30) : (210, 30 + fee * 10), (choice.Seconds, choice.Money));
    }

    [Fact]
    public void ADearerRide_LosesToACheaperOne_ThatTakesALittleLonger()
    {
        var o = Rides(metro: 200, bus: 205, both: 190) with { MetroFares = 3, BusFares = 2, BothFares = 5 };
        Assert.Equal(ShopMode.Bus, TripChooser.Choose(o, Here, Here, false, 1000, 0, prices: Usual).Mode);
        Assert.Equal(new TripChoice(ShopMode.Metro, 190, Line), TripChooser.Choose(o, Here, Here, false, 1000, 0));
        Assert.Equal((true, false), (default(TripPrices).BusToMetro(o), Usual.BusToMetro(o)));
    }

    [Fact] public void WalkingIsFree() =>
        Assert.Equal(new TripChoice(ShopMode.Walk, 220), TripChooser.Choose(Rides(metro: 200) with { MetroFares = 3 }, Here, Here, false, 150, TripChooser.ParkingSeconds, 220, Usual));

    [Fact] public void NoWayAtAll_CostsNoMoney() => Assert.Equal(new TripChoice(ShopMode.Car, None), TripChooser.Choose(Rides(), Here, Here, false, None, 0, prices: Usual, fee: 1.5f));

    // ---- park and ride ----

    private static TripChoice ParkRide(float drive, RideQuote rest, float remembered = 0, float fee = 0, TripPrices prices = default) =>
        TripChooser.ParkRide(drive, remembered, TripChooser.BestRide(rest, prices), fee, prices);

    [Theory]
    [InlineData(0, 310)]
    [InlineData(200, 310)]
    [InlineData(400, 460)] // it took longer last time
    public void ParkRide_TakesTheDrive_TheSpace_AndTheRide(float remembered, float seconds) =>
        Assert.Equal(new TripChoice(ShopMode.ParkRide, seconds, Line), ParkRide(100, Rides(metro: 150), remembered));

    [Fact] public void ParkRide_CostsFuel_HalfTheFee_AndTheFare() =>
        Assert.Equal(20 + 15 + 30, ParkRide(100, Rides(metro: 150) with { MetroFares = 3 }, fee: 1.5f, prices: Usual).Money, 3);

    [Fact] public void ParkRide_GoesOnByWhicheverRideCostsLeast()
    {
        var rest = new RideQuote(150, Line, 155, OtherLine, 200, Line) { MetroFares = 3, BusFares = 2, BothFares = 5 };
        Assert.Equal(OtherLine, ParkRide(100, rest, prices: Usual).Ride);
        Assert.Equal(Line, ParkRide(100, rest).Ride);
    }

    [Theory]
    [InlineData(310, false)] // just as good is not good enough
    [InlineData(311, true)]
    [InlineData(None, true)]
    public void ParkRide_HasToBeatTheUsualWay(float usual, bool expected) => Assert.Equal(expected, ParkRide(100, Rides(metro: 150)).Beats(new TripChoice(ShopMode.Car, usual)));

    [Fact] public void ParkRide_NeedsARideAndARoad()
    {
        var no = new TripChoice(ShopMode.Car, None);
        Assert.False(ParkRide(100, Rides()).Beats(no));
        Assert.False(ParkRide(None, Rides(metro: 150)).Beats(no));
    }
}
