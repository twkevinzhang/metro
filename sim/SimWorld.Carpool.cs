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
        var from = car.ComesIn && !IsGate(car.From) ? GateFor(car.To, car.PartyId, inbound: true) : car.From;
        if (from < 0) OnPartyArrive(car.PartyId, true, 0);
        else Dispatch(new TripRequest(new(TripPurpose.Party, car.PartyId), car.Kind, from, car.To, FromOutside: car.ComesIn, DepotCell: car.Lot));
    }

    private void OnPartyArrive(int id, bool failed, float travel)
    {
        var there = _carpool.Arrived(id);
        if (there.Place >= 0) ParkedThere(there, failed, travel);
        else foreach (var (token, lost, _) in there.Riders) PersonTripEnded(token, failed, travel + lost);
    }
}
