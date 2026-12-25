namespace OpenCity.Sim;

/// <summary>What an event asks of the rest of the city.</summary>
public abstract record EventEvent;

/// <summary>A guest sets out for the venue. How the trip ended is to be told to <see cref="Crowd.Arrived"/>.</summary>
/// <param name="Guest">Their number for the day.</param>
/// <param name="Home">The building they live in, -1 for somebody from outside the map.</param>
public sealed record GuestSetsOut(int Guest, int Home, int Venue, bool CarFree) : EventEvent;

/// <summary>A guest leaves the venue for where they came from. Nobody waits to hear how that trip ended.</summary>
public sealed record GuestGoesHome(int Guest, int Venue, int Home, bool CarFree) : EventEvent;

/// <summary>People have got in and paid: the money is the city's at once.</summary>
public sealed record Paid(int Venue, int Amount) : EventEvent;

/// <summary>The event is over: whoever is still on the way need come no further. Each one stopped is to be told to <see cref="Crowd.Dropped"/>.</summary>
public sealed record LatecomersTurnBack : EventEvent;
