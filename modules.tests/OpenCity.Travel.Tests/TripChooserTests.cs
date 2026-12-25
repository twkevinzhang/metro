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
}
