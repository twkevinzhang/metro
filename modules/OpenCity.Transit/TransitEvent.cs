namespace OpenCity.Sim;

/// <summary>What happens in public transport that somebody else has to act on. It is told the moment it happens, not at the end of the step.</summary>
public abstract record TransitEvent;

/// <summary>A bus sets off. When stop and destination are one and the same it arrives before this has been dealt with.</summary>
public sealed record BusGo(TripRequest Trip) : TransitEvent;

/// <summary>A bus is taken off the road, wherever it is.</summary>
public sealed record BusRecall(TripOwner Bus) : TransitEvent;

/// <summary>A passenger got there, so many physics seconds after leaving the door.</summary>
public sealed record RideArrived(int Token, float Seconds) : TransitEvent;

/// <summary>A passenger got no further than here by transit. <paramref name="From"/> or <paramref name="To"/> is <see cref="RidePlan.OffMap"/> for an end outside; <paramref name="Start"/> is when the whole trip began.</summary>
public sealed record Stranded(int Token, int From, int To, double Start) : TransitEvent;

/// <summary><see cref="MetroService.StationLift"/> is worked out afresh after lines or stations changed. The passengers this puts out are heard of only afterwards.</summary>
public sealed record StationLiftChanged : TransitEvent;

/// <summary>Off the bus with the metro still to take.</summary>
internal sealed record ToMetro(int Token, int Stop, Doorsteps To, double Start, RidePlan Plan, double Now) : TransitEvent;

/// <summary>Out of the last station with a bus still to catch; without one the passenger drives on from <paramref name="DriveFrom"/>.</summary>
internal sealed record ToBus(int Token, int Station, int DriveFrom, Doorsteps To, double Start, RidePlan Plan, double Now) : TransitEvent;
