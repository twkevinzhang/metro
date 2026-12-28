namespace OpenCity.Sim;

/// <summary>A place where a ride lets people off, how many cells they walk from there, and the physics seconds to it from the door they left.</summary>
public readonly record struct RideEnd(Int2 Cell, int Reach, float Seconds);
