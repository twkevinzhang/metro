namespace OpenCity.Sim;

/// <summary>One end of a walk: the cell of street, and the side of it (a <see cref="Dir4"/>) with the door; without a side it is a bus stop, on either kerb.</summary>
public readonly record struct Footing(int Cell, int Side = -1)
{
    public static implicit operator Footing(int cell) => new(cell);
}

/// <summary>Where a walk can begin or end: at whichever door of a building is best, or at one place in the street. None at all for a building without a street.</summary>
public readonly struct Doorsteps
{
    private readonly Footing _one;
    private readonly Doorway[]? _doors;

    public Doorsteps(int cell, int side = -1) => _one = new(cell, side);
    private Doorsteps(Doorway[] doors) => _doors = doors;

    /// <summary>The doors, where it is a building.</summary>
    public Doorway[]? Building => _doors;
    public int Count => _doors?.Length ?? 1;
    public Footing this[int i] => _doors is null ? _one : _doors[i].Foot;

    /// <summary>The road cell at the main door, -1 without any.</summary>
    public int Cell => Count > 0 ? this[0].Cell : -1;

    public static implicit operator Doorsteps(int cell) => new(cell);
    public static implicit operator Doorsteps(Footing one) => new(one.Cell, one.Side);
    public static implicit operator Doorsteps(Doorway[] doors) => new(doors);
}

/// <summary>How long people take on foot, in physics seconds, by whichever doors make for the shortest way.</summary>
public interface IFootways
{
    /// <summary>What a walk would take, or +inf where nobody would walk it.</summary>
    float Seconds(Doorsteps from, Doorsteps to);
    /// <summary>Somebody sets out: how long that takes, and between which two doors. There is always a way for those who are out already.</summary>
    float SetOut(Doorsteps from, Doorsteps to, double now, out Footing left, out Footing reached);
    /// <summary>The share of the way between two places that leads along walkways, 0 to 1.</summary>
    float OnWalkways(Footing from, Footing to) => 0;
    /// <summary>Whether there are walkways at all: only then can anybody get farther than usual.</summary>
    bool HasWalkways => false;
}

/// <summary>How far people walk: a cell along a walkway counts for less than one along a road.</summary>
public static class WalkReach
{
    /// <summary>What a cell along a walkway counts for.</summary>
    public const float OnWalkway = 2 / 3f;

    /// <summary>The cells farthest away that anybody walks to who usually goes this far, for a first look around.</summary>
    public static int Most(this IFootways? feet, int cells) => feet is { HasWalkways: true } ? (int)(cells / OnWalkway + 0.01f) : cells;

    /// <summary>Whether two places are near enough to each other for somebody who usually goes <paramref name="most"/> cells (Manhattan).</summary>
    public static bool Within(this IFootways? feet, Footing from, Footing to, int most)
    {
        var cells = Grid.FromIndex(from.Cell).ManhattanTo(Grid.FromIndex(to.Cell));
        // the way itself is asked for only where it matters
        return cells <= most || cells <= feet.Most(most) && Within(cells, most, feet!.OnWalkways(from, to));
    }

    /// <param name="share">The share of the way that leads along walkways.</param>
    public static bool Within(int cells, int most, float share) => cells * (1 - (1 - OnWalkway) * share) <= most + 0.01f;
}

/// <summary>Where a walk begins or ends: at a building on a street cell, at a bus stop, or at a metro station by its building number.</summary>
public enum WalkEndKind : byte { Door, Stop, Station }

/// <param name="Side">The side of the street cell it is on, or for a station the side the door is on; -1 where that is not known.</param>
public readonly record struct WalkEnd(WalkEndKind Kind, int At, int Side = -1);

/// <summary>Somebody on foot: all the way to work or home, or to, from or between rides; and when they set off and will be there. Only for those who watch: the trip itself does not go by it.</summary>
public readonly record struct OnFoot(int Token, WalkEnd From, WalkEnd To, double Left, double Due);
