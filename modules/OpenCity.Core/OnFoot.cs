namespace OpenCity.Sim;

/// <summary>One end of a walk: the cell of street, and the side of it (a <see cref="Dir4"/>) with the door; without a side it is a bus stop, on either kerb.</summary>
public readonly record struct Footing(int Cell, int Side = -1)
{
    public static implicit operator Footing(int cell) => new(cell);
}

/// <summary>How long people take on foot, in physics seconds.</summary>
public interface IFootways
{
    /// <summary>What a walk would take, or +inf where nobody would walk it.</summary>
    float Seconds(Footing from, Footing to);
    /// <summary>Somebody sets out: how long that takes. There is always a way for those who are out already.</summary>
    float SetOut(Footing from, Footing to, double now);
}

/// <summary>Where a walk begins or ends: at the building on a street cell, at a bus stop, or at a metro station by its building number.</summary>
public enum WalkEndKind : byte { Door, Stop, Station }

public readonly record struct WalkEnd(WalkEndKind Kind, int At);

/// <summary>Somebody on foot: all the way to work or home, or to, from or between rides; and when they set off and will be there. Only for those who watch: the trip itself does not go by it.</summary>
public readonly record struct OnFoot(int Token, WalkEnd From, WalkEnd To, double Left, double Due);
