namespace OpenCity.Sim;

/// <summary>Where a walk begins or ends: at the building on a street cell, at a bus stop, or at a metro station by its building number.</summary>
public enum WalkEndKind : byte { Door, Stop, Station }

public readonly record struct WalkEnd(WalkEndKind Kind, int At);

/// <summary>Somebody on foot: all the way to work or home, or to, from or between rides; and when they set off and will be there. Only for those who watch: the trip itself does not go by it.</summary>
public readonly record struct OnFoot(int Token, WalkEnd From, WalkEnd To, double Left, double Due);
