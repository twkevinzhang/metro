namespace OpenCity.Sim;

/// <summary>Where trips leave for the road, and where word of how they ended comes back.</summary>
public sealed partial class SimWorld
{
    /// <summary>
    /// Puts a vehicle on the road, or on its way to a gate. A trip that ends where it starts arrives within this very call,
    /// so whatever is to be found on arrival has to be written down before.
    /// </summary>
    private void Dispatch(in TripRequest trip) => Traffic.Send(AtDoors(trip), Clock.PhysicsSeconds);

    /// <summary>Writes down which building stands on a cell, -1 for none, and lets traffic know whom it can drive in to.</summary>
    private void Occupy(int cell, int id)
    {
        BuildingAt[cell] = id;
        Traffic.SetLot(cell, id);
    }

    private void OnTripEnd(TripResult trip)
    {
        var (who, failed, travelPhysics) = (trip.Owner, trip.Failed, trip.Seconds);
        Rail.Ended(who.Number, failed);
        switch (who.Purpose)
        {
            case TripPurpose.Person: Life.TripEnded(who.Id, failed, travelPhysics); break;
            case TripPurpose.Party: OnPartyArrive(who.Id, failed, travelPhysics, trip.At); break;
            case TripPurpose.Bus: OnBusArrive(who.Id, failed); break;
            case TripPurpose.Visitor: OnVisitorArrive(who.Id, failed); break;
            case TripPurpose.Fire: OnResponderArrive(KindFireEngine, who.Id, failed); break;
            case TripPurpose.Ambulance: OnResponderArrive(KindAmbulance, who.Id, failed); break;
            case TripPurpose.Patrol: OnPatrolArrive(who.Id, failed); break;
            case TripPurpose.Freight: OnLorryArrive(who.Id, failed, travelPhysics, trip.At); break;
            case TripPurpose.Delivery: OnDeliveryArrive(who.Id, failed, travelPhysics, trip.At); break;
            case TripPurpose.Wholesale: OnMarketLorry(who.Id, failed, travelPhysics, trip.At); break;
            case TripPurpose.Garbage: OnGarbageTruckArrive(who.Id, failed); break;
        }
    }
}
