namespace OpenCity.Sim;

/// <summary>Shared cars on their way to the road and back; who shares with whom is up to <see cref="Carpool"/>.</summary>
public sealed partial class SimWorld
{
    private readonly Carpool _carpool;

    /// <inheritdoc cref="Carpool.WaitingForCompany"/>
    public int WaitingForCompany => _carpool.WaitingForCompany;
    /// <inheritdoc cref="Carpool.PeopleInCars"/>
    public int PeopleInCars => _carpool.PeopleInCars;
    public int CarsWithPeople => _carpool.CarsWithPeople;

    internal void InCars(List<CarRider> into) => _carpool.Riders(into);

    private void OnCarLeaves(CarLeaves car)
    {
        // the gate may have gone while they were waiting for each other
        var from = car.ComesIn && !IsGate(car.From) ? GateFor(CarDoors(car.ToLot) is { Length: > 0 } doors ? doors : Doors.Street(car.To), car.PartyId, inbound: true) : car.From;
        if (from < 0)
        {
            OnPartyArrive(car.PartyId, true, 0, car.To);
            return;
        }
        // by now there may be a quicker door than when the first of them came out
        var trip = AtDoors(new TripRequest(new(TripPurpose.Party, car.PartyId), car.Kind, from, car.To, FromOutside: car.ComesIn, FromLot: car.FromLot, ToLot: car.ToLot));
        _carpool.TookDoor(car.PartyId, trip.From);
        Traffic.Send(trip, Clock.PhysicsSeconds);
    }

    /// <param name="at">The road cell the car went to in the end.</param>
    private void OnPartyArrive(int id, bool failed, float travel, int at)
    {
        var there = _carpool.Arrived(id) with { To = at };
        if (there.Place >= 0) ParkedThere(there, failed, travel);
        else foreach (var (token, lost, goal) in there.Riders)
            if (!failed && goal >= 0) WalkHome(token, there.To, goal, travel + lost);
            else PersonTripEnded(token, failed, travel + lost);
    }
}
