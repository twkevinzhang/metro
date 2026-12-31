namespace OpenCity.Sim;

/// <summary>What a vehicle is on the road for, which says who has to hear how its trip ended.</summary>
public enum TripPurpose : byte
{
    /// <summary>A resident or commuter, by the token of <c>Residents</c>.</summary>
    Person,
    /// <summary>Drives through without stopping: nobody asks after it.</summary>
    Passing,
    Garbage,
    /// <summary>Restocks a mall.</summary>
    Delivery,
    /// <summary>To the wholesale market, or from there to a mall.</summary>
    Wholesale,
    /// <summary>A firm's own lorry.</summary>
    Freight,
    Patrol, Fire, Ambulance,
    /// <summary>To a park or home from one.</summary>
    Visitor,
    Bus,
    /// <summary>People sharing a car.</summary>
    Party,
}

/// <summary>Whose trip it is: what for, and which one of those.</summary>
public readonly record struct TripOwner(TripPurpose Purpose, int Id)
{
    // each purpose counts down from its base; the ids stay small enough to keep clear of the next one
    private const int GarbageBase = -1000, WholesaleBase = -200_000_000, DeliveryBase = -400_000_000, FreightBase = -500_000_000, PatrolBase = -600_000_000, FireBase = -700_000_000,
        AmbulanceBase = -750_000_000, VisitorBase = -800_000_000, BusBase = -1_000_000_000, PartyBase = -1_500_000_000;

    /// <summary>The owner as one number. Gates that are equally near share their traffic out by it, so another number means another way out of town.</summary>
    public int Number => Purpose switch
    {
        TripPurpose.Person => Id,
        TripPurpose.Garbage => GarbageBase - Id,
        TripPurpose.Wholesale => WholesaleBase - Id,
        TripPurpose.Delivery => DeliveryBase - Id,
        TripPurpose.Freight => FreightBase - Id,
        TripPurpose.Patrol => PatrolBase - Id,
        TripPurpose.Fire => FireBase - Id,
        TripPurpose.Ambulance => AmbulanceBase - Id,
        TripPurpose.Visitor => VisitorBase - Id,
        TripPurpose.Bus => BusBase - Id,
        TripPurpose.Party => PartyBase - Id,
        _ => -1,
    };

    /// <summary>The owner behind a <see cref="Number"/>. Vehicles passing through all share one number, so they come back with id 0.</summary>
    public static TripOwner Of(int number) => number switch
    {
        <= PartyBase => new(TripPurpose.Party, PartyBase - number),
        <= BusBase => new(TripPurpose.Bus, BusBase - number),
        <= VisitorBase => new(TripPurpose.Visitor, VisitorBase - number),
        <= AmbulanceBase => new(TripPurpose.Ambulance, AmbulanceBase - number),
        <= FireBase => new(TripPurpose.Fire, FireBase - number),
        <= PatrolBase => new(TripPurpose.Patrol, PatrolBase - number),
        <= FreightBase => new(TripPurpose.Freight, FreightBase - number),
        <= DeliveryBase => new(TripPurpose.Delivery, DeliveryBase - number),
        <= WholesaleBase => new(TripPurpose.Wholesale, WholesaleBase - number),
        <= GarbageBase => new(TripPurpose.Garbage, GarbageBase - number),
        < 0 => new(TripPurpose.Passing, 0),
        _ => new(TripPurpose.Person, number),
    };
}

/// <summary>A vehicle to be sent from one road cell to another.</summary>
/// <param name="Kind">One of <see cref="VehicleKinds"/>.</param>
/// <param name="FromOutside">It drives up from beyond the edge of the map and enters through the gate <paramref name="From"/>.</param>
/// <param name="ToOutside">A bus that drives on off the map at <paramref name="To"/>, a gate, in place of standing there.</param>
/// <param name="FromLot">The building it comes out of, -1 when it sets off in the street. Whoever puts it on the road picks the door.</param>
/// <param name="ToLot">The building it goes into, -1 when it stops in the street.</param>
/// <param name="FromSide">The side of <paramref name="From"/> (a <see cref="Dir4"/>) with the building it comes out of, -1 for the street itself.</param>
/// <param name="ToSide">The same for <paramref name="To"/>.</param>
public readonly record struct TripRequest(TripOwner Owner, byte Kind, int From, int To, bool FromOutside = false, bool ToOutside = false,
    int FromLot = -1, int ToLot = -1, int FromSide = -1, int ToSide = -1);

public enum TripOutcome : byte { Arrived, NoRoute, RoadGone, TurnedBack, GaveUp }

/// <summary>How a trip ended, and the physics seconds it took.</summary>
/// <param name="At">The road cell it was bound for by then, or -1.</param>
public readonly record struct TripResult(TripOwner Owner, TripOutcome Outcome, float Seconds, int At = -1)
{
    public bool Failed => Outcome != TripOutcome.Arrived;
}
