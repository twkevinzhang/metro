namespace OpenCity.Sim.Tests;

public class CarpoolTests
{
    private const int Main = 80, Island = 84;

    private readonly SimClock _clock = new();
    private readonly CarpoolSettings _settings = new();
    private readonly List<CarLeaves> _left = [];
    private readonly Carpool _pool;
    private Action<CarLeaves>? _answer;

    public CarpoolTests()
    {
        var roads = new RoadNetwork();
        for (var x = 20; x <= 140; x++)
        {
            roads.Set(Grid.Index(x, Main), 2);
            roads.Set(Grid.Index(x, Island), 2);
        }
        var components = new RoadComponents(roads);
        components.Recompute();
        _pool = new Carpool(components, _clock, _settings, car =>
        {
            _left.Add(car);
            _answer?.Invoke(car);
        });
    }

    private static int At(int x, int street = Main) => Grid.Index(x, street);

    private void Join(int token, int from = 30, int to = 100, byte kind = VehicleKinds.Car, bool comesIn = false, float lost = 0, int street = Main) =>
        _pool.Join(At(from, street), At(to, street), new(token, lost), kind, comesIn);

    private void Wait(int minutes)
    {
        for (var m = 0; m < minutes; m++)
        {
            for (var t = 0; t < SimClock.TicksPerGameMinute; t++) _clock.Advance();
            _pool.Minute();
        }
    }

    [Fact] public void AFullCarLeavesAtOnce_TheNextPersonWaits()
    {
        for (var i = 0; i < 5; i++) Join(i);

        Assert.Equal(new CarLeaves(0, At(30), At(100), false, VehicleKinds.Car), Assert.Single(_left));
        Assert.Equal((4, 1, 1), (_pool.PeopleInCars, _pool.CarsWithPeople, _pool.WaitingForCompany));

        Wait(Carpool.ShareMinutes - 1);
        Assert.Single(_left);
        Wait(1);
        Assert.Equal(1, _left[^1].PartyId);
        Assert.Equal((5, 2, 0), (_pool.PeopleInCars, _pool.CarsWithPeople, _pool.WaitingForCompany));
    }

    [Fact] public void OneSeat_NobodyWaits()
    {
        _settings.Seats = 1;
        for (var i = 0; i < 3; i++) Join(i);
        Assert.Equal([0, 1, 2], _left.Select(c => c.PartyId));
        Assert.Equal(0, _pool.WaitingForCompany);
    }

    [Fact] public void SeatsChangedOnTheWay_CountFromTheNextPerson()
    {
        Join(1);
        Join(2);
        _settings.Seats = 2;
        Assert.Empty(_left);
        Join(3);
        Assert.Single(_left);
        Assert.Equal(3, _pool.PeopleInCars);
    }

    [Fact] public void TheCarGoesFromAndToWhereTheFirstPersonDoes()
    {
        _settings.Seats = 2;
        Join(1, 30, 100);
        Join(2, 40, 110);
        Assert.Equal((At(30), At(100)), (_left[0].From, _left[0].To));
    }

    [Theory]
    [InlineData(41, 100, VehicleKinds.Car, false, Main)]
    [InlineData(30, 111, VehicleKinds.Car, false, Main)]
    [InlineData(30, 100, VehicleKinds.Commuter, false, Main)]
    [InlineData(30, 100, VehicleKinds.Car, true, Main)]
    [InlineData(30, 100, VehicleKinds.Car, false, Island)]
    public void OnlyThoseGoingTheSameWay_ShareACar(int from, int to, byte kind, bool comesIn, int street)
    {
        _settings.Seats = 2;
        Join(1);
        Join(2, from, to, kind, comesIn, street: street);
        Assert.Empty(_left);
        Assert.Equal(2, _pool.WaitingForCompany);
    }

    [Fact] public void ThoseComingIn_ShareWhicheverGateTheyWereGiven()
    {
        _settings.Seats = 2;
        Join(1, from: 20, comesIn: true);
        Join(2, from: 140, comesIn: true);
        Assert.Equal((At(20), true), (_left[0].From, _left[0].ComesIn));
    }

    [Fact] public void ACarThereBeforeSendingReturns_IsAlreadyOnTheBooks()
    {
        IReadOnlyList<Rider> met = [];
        _answer = car => met = _pool.Arrived(car.PartyId).Riders;
        _settings.Seats = 2;
        Join(7, lost: 3);
        Join(8);
        Assert.Equal([new Rider(7, 3), new Rider(8, 0)], met);
        Assert.Equal(0, _pool.CarsWithPeople);
    }

    [Fact] public void SomebodySetsOffAgainAsTheirCarArrives_StartsANewParty()
    {
        _settings.Seats = 1;
        _answer = car =>
        {
            foreach (var p in _pool.Arrived(car.PartyId).Riders)
                if (p.Token == 1) Join(2);
        };
        Join(1);
        Assert.Equal([0, 1], _left.Select(c => c.PartyId));
        Assert.Equal(0, _pool.PeopleInCars);
    }

    [Fact] public void ACar_ArrivesOnlyOnce()
    {
        _settings.Seats = 1;
        Join(1);
        Assert.Single(_pool.Arrived(0).Riders);
        Assert.Empty(_pool.Arrived(0).Riders);
        Assert.Empty(_pool.Arrived(99).Riders);
    }

    [Fact] public void PartiesLeaveInTheOrderTheyFormed()
    {
        Join(1, 30);
        Join(2, 60);
        Join(3, 90, 130);
        Wait(Carpool.ShareMinutes);
        Assert.Equal([At(30), At(60), At(90)], _left.Select(c => c.From));
    }

    [Fact] public void PeopleShareACar_OnlyToTheSameCarPark()
    {
        const int here = 5, there = 6;
        void Park(int token, int car, int place, int to) => _pool.Join(At(30), At(to), new(token, 0, 9), VehicleKinds.Car, false, car, place, toLot: place);

        Park(1, 40, here, 100);
        Assert.Equal((40, -1), (_pool.CarTo(At(35), VehicleKinds.Car, false, here), _pool.CarTo(At(35), VehicleKinds.Car, false, there)));
        Assert.Equal(-1, _pool.CarTo(At(60), VehicleKinds.Car, false, here));
        Assert.Equal(-1, _pool.CarTo(At(30), VehicleKinds.Commuter, false, here));
        Park(2, 41, there, 101);
        Join(3); // needs no space
        Assert.Equal(3, _pool.WaitingForCompany);
        Assert.Empty(_left);

        for (var i = 4; i < 7; i++) Park(i, 40, here, 100);
        Assert.Equal(here, Assert.Single(_left).ToLot);
        Assert.Equal(-1, _pool.CarTo(At(30), VehicleKinds.Car, false, here));
        var there4 = _pool.Arrived(_left[0].PartyId);
        Assert.Equal([1, 4, 5, 6], there4.Riders.Select(r => r.Token));
        Assert.Equal((At(100), here), (there4.To, there4.Place));
        Assert.All(there4.Riders, r => Assert.Equal(9, r.Goal));
    }
}
