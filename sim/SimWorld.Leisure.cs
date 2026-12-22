namespace OpenCity.Sim;

/// <summary>Park visitors, by the names the rest of the city knows them by; <see cref="Visitors"/> does the work.</summary>
public sealed partial class SimWorld
{
    /// <summary>Visitor cars on the road, to a park or back home.</summary>
    public int VisitorCarsOut => _civic.Visitors.CarsOut;

    private void LeisureMinute(int minute) => _civic.VisitorsMinute(minute);

    private void OnVisitorArrive(int trip, bool failed) => _civic.Visitors.Arrived(trip, failed);

    /// <summary>Closes a park's day; returns what its visitors paid at the gate.</summary>
    private long CloseParkDay(Building park)
    {
        long visitors = _civic.Visitors.CloseDay(park.Id);
        return park.Kind == BuildingKind.AmusementPark ? visitors * Specs.AmusementTicket : 0;
    }

    private int ResidentsInReach(Building b, int radius) => _civic.Visitors.ResidentsInReach(b.Lot, radius);
}
