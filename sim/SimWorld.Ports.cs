namespace OpenCity.Sim;

/// <summary>The two landmarks of the third stage: the freight station, by which goods come and go beside the highway, and the airport, by which shoppers and guests do.</summary>
public sealed partial class SimWorld
{
    private const int PortStage = 2;

    // ---- the freight station ----

    /// <summary>Which lorries have a place at the freight station. There is nothing in it in a city without one.</summary>
    public Railhead Rail { get; }

    /// <summary>The freight station, as long as it has power, water and a street that lorries get to; null otherwise.</summary>
    public Building? OpenStation => LandmarkOf(PortStage) is { Kind: BuildingKind.FreightStation, HasUtilities: true } b && Doors.ForCars(b.Doors).Length > 0 ? b : null;

    /// <summary>Where goods leave town that come out of these doors: at the freight station while it has room, if that is quicker, and by the highway otherwise.</summary>
    /// <returns>The road cell to go to, -1 when there is none; the door to come out of, -1 for the main one; and the station, -1 for a gate.</returns>
    private (int Dest, int Door, int Station) WayOutOfTown(Doorway[] doors, int who)
    {
        var gate = GateFor(doors, who, inbound: false);
        if (Rail.TakesOut && OpenStation is { } station)
        {
            var way = Traffic.Paths.Quickest(doors, Doors.ForCars(station.Doors));
            if (float.IsFinite(way.Seconds) && (gate < 0 || way.Seconds < Traffic.Paths.Seconds(doors, Doors.Street(gate)))) return (way.To.Cell, way.From.Cell, station.Id);
        }
        // a park that cannot reach any gate still tries, and the failed delivery counts against its site
        if (gate < 0 && Gates.Count > 0) gate = Gates[0];
        return (gate, gate < 0 || doors.Length < 2 ? -1 : Traffic.Paths.Quickest(doors, Doors.Street(gate)).From.Cell, -1);
    }

    /// <summary>What a load to these doors would take from the freight station, null while none can be had there.</summary>
    private Offer? ByRail(Doorway[] doors)
    {
        if (!Rail.TakesIn || OpenStation is not { } station) return null;
        var way = Traffic.Paths.Quickest(Doors.ForCars(station.Doors), doors);
        return float.IsFinite(way.Seconds) ? Offer.FromOutside(way.From.Cell, way.Seconds, way.To.Cell, station.Id) : null;
    }

    /// <summary>A load that was ordered from outside is about to set out: one from the freight station takes a place there.</summary>
    private void NoteRail(in Shipment load)
    {
        if (load.Park < 0 && load.Trip.FromLot >= 0) Rail.Leaves(load.Trip.Owner.Number, inbound: true);
    }

    /// <summary>Logistics parks in use that could take their goods to a freight station here, how many game minutes that takes on average, and how many of them would: the others are out of town sooner by the highway.</summary>
    public (int Parks, float Minutes, int Sooner) StationReach(Int2 lot)
    {
        var to = Doors.ForCars(DoorsAt(lot, BuildingKind.FreightStation));
        var (count, sum, sooner) = (0, 0f, 0);
        foreach (var b in Buildings)
        {
            if (b is not { Industry: IndustryKind.Logistics, Abandoned: false } || Traffic.Paths.Seconds(Doors.ForCars(b.Doors), to) is var seconds && !float.IsFinite(seconds)) continue;
            count++;
            sum += CalendarMinutes(seconds);
            var gate = GateFor(Doors.ForCars(b.Doors), b.Id, inbound: false);
            if (gate < 0 || seconds < Traffic.Paths.Seconds(Doors.ForCars(b.Doors), Doors.Street(gate))) sooner++;
        }
        return (count, count > 0 ? sum / count : 0, sooner);
    }

    // ---- the airport ----

    /// <summary>Who has landed at the airport. There is nothing in it in a city without one.</summary>
    public Airport Flights { get; } = new();

    /// <summary>The airport, as long as it has power, water and a street that cars get to; null otherwise.</summary>
    public Building? OpenAirport => LandmarkOf(PortStage) is { Kind: BuildingKind.Airport, HasUtilities: true } b && Doors.ForCars(b.Doors).Length > 0 ? b : null;

    /// <summary>The guests of today's event and fair who flew in, by the number of their trip: they fly home as well.</summary>
    private readonly HashSet<int> _flew = [];

    private static int GuestOf(int token) => ~token & ~GuestGoingHome;

    /// <summary>Whether there is a seat left for a guest: those of the shoppers who are still to come are taken.</summary>
    private bool HasSeat => Flights.Landed + Outsiders.StillToLand < PortSpecs.Seats;

    /// <summary>Those who shop here and flew in go by a rented car, which needs no space at the airport, or by any ride.</summary>
    private static SetsOut FromAirport(int airport, int mall, int who, int token) => FromOutside(mall, who, token) with { From = airport };

    /// <summary>Game minutes from an airport to a mall, the way somebody would choose who sets out now; endless when they could not come.</summary>
    private float MinutesFromAirport(int airport, int mall) => MinutesTo(mall, FromAirport(airport, mall, mall, 0));

    private void AirportMinute(int minute)
    {
        Outsiders.Flying = OpenAirport is not null;
        if (minute == FairLooksAt) Flights.GuestsFly = OpenAirport is { } port && EventVenue is { } hall
            && WayOf(0, new(port.Doors, port.Id), new(hall.Doors, hall.Id), carFree: false).Trip.Beats(WayOf(0, new(null, -1), new(hall.Doors, hall.Id), carFree: false).Trip);
    }

    /// <summary>Seats left today for people who come to shop: the guests of an event come first, when they would rather fly.</summary>
    private int SeatsForShoppers => OpenAirport is null ? 0
        : Math.Max(0, PortSpecs.Seats - (Flights.GuestsFly ? (Crowd.Running is null ? 0 : Crowd.FromOutside) + (Fair.Running is null ? 0 : Fair.FromOutside) : 0));

    /// <summary>How many a day would fly in to shop with an airport here, going by the malls there are and the traffic now.</summary>
    public int FlightGuestsAt(Int2 lot)
    {
        var from = Doors.ForCars(DoorsAt(lot, BuildingKind.Airport));
        if (from.Length == 0) return 0;
        var guests = 0;
        foreach (var b in Buildings)
            if (b is { IsMall: true } && ShopRules.IsOpen(View, b.Id)) guests += OutsideShoppers.Expected(b.Level, MinutesBetween(from, b.Doors));
        return Math.Min(PortSpecs.Seats, guests);
    }

    /// <summary>The apartments that an airport here would make unhealthy, those not included that would have to make way.</summary>
    public List<Building> DirtiedByAirport(Int2 lot)
    {
        var size = Specs.Size(BuildingKind.Airport);
        return [.. Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false } && Reach.Beside(lot, size, b.Cell, CivicSpecs.DirtRadius)
            && !(b.Cell.X >= lot.X && b.Cell.Y >= lot.Y && b.Cell.X < lot.X + size && b.Cell.Y < lot.Y + size)).Select(b => b!)];
    }

    // ---- saves ----

    internal void CapturePorts(SaveGame.Data d)
    {
        (d.LastRail, d.LastAirport) = (Budget.LastRail, Budget.LastAirport);
        if (LandmarkOf(PortStage) is not { } port) return;
        if (port.Kind == BuildingKind.FreightStation) d.Rail = Rail.Capture();
        else d.Airport = Flights.Capture();
    }

    private void RestorePorts(SaveGame.Data d)
    {
        (Budget.LastRail, Budget.LastAirport) = (d.LastRail, d.LastAirport);
        if (d.Rail is { } rail) Rail.Restore(rail);
        if (d.Airport is { } airport) Flights.Restore(airport);
        Outsiders.Flying = OpenAirport is not null;
    }
}
