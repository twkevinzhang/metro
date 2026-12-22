namespace OpenCity.Sim;

/// <summary>Where trips leave for the road, and where word of how they ended comes back.</summary>
public sealed partial class SimWorld
{
    /// <summary>
    /// Puts a vehicle on the road, or on its way to a gate. A trip that ends where it starts arrives within this very call,
    /// so whatever is to be found on arrival has to be written down before.
    /// </summary>
    private void Dispatch(in TripRequest trip)
    {
        if (trip.FromOutside) EnterCity(trip.From, trip.To, trip.Owner.Number, trip.Kind);
        else Traffic.Spawn(trip.From, trip.To, trip.Owner.Number, trip.Kind, Clock.PhysicsSeconds);
    }

    private void OnArrive(int owner, bool failed, float travelPhysics)
    {
        var who = TripOwner.Of(owner);
        switch (who.Purpose)
        {
            case TripPurpose.Person: FinishTrip(who.Id, failed, travelPhysics); break;
            case TripPurpose.Party: OnPartyArrive(who.Id, failed, travelPhysics); break;
            case TripPurpose.Bus: OnBusArrive(who.Id, failed); break;
            case TripPurpose.Visitor: OnVisitorArrive(who.Id, failed); break;
            case TripPurpose.Fire: OnResponderArrive(KindFireEngine, who.Id, failed); break;
            case TripPurpose.Ambulance: OnResponderArrive(KindAmbulance, who.Id, failed); break;
            case TripPurpose.Patrol: OnPatrolArrive(who.Id, failed); break;
            case TripPurpose.Freight: OnLorryArrive(who.Id, failed, travelPhysics); break;
            case TripPurpose.Delivery: OnDeliveryArrive(who.Id, failed, travelPhysics); break;
            case TripPurpose.Garbage: OnGarbageTruckArrive(who.Id, failed); break;
        }
    }
}
