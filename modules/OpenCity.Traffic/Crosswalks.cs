namespace OpenCity.Sim;

/// <summary>
/// The crosswalks between junctions, where no light says whose turn it is: cars wait for people on foot, but not without end.
/// After a while of people crossing one behind the other the cars have theirs.
/// </summary>
internal sealed class Crosswalks
{
    /// <summary>Physics seconds that people may cross without a break, and that the cars are then let through.</summary>
    public const double Walks = 20, Drives = 10;
    /// <summary>Over how many seconds it is reckoned how busy a crosswalk is, and how long a car waits at one on average.</summary>
    private const double CountSeconds = 30, Waits = 4;

    private readonly double[] _since = new double[Grid.CellCount], _until = new double[Grid.CellCount];
    private readonly double[] _taken = new double[Grid.CellCount], _counted = new double[Grid.CellCount];

    /// <summary>The time on the city's clock.</summary>
    public double Now { get; set; }

    /// <summary>Whether anybody has ever crossed: until then nothing else has to be asked.</summary>
    public bool Any { get; private set; }

    /// <summary>Somebody comes to a crosswalk and will be over it by <paramref name="across"/>.</summary>
    public void Let(int cell, double now, double across)
    {
        Any = true;
        // only after a real gap does it begin anew: else a crowd with small ones in it would hold the cars for ever
        if (now >= _until[cell] + Drives) _since[cell] = now;
        _until[cell] = Math.Max(_until[cell], across);
        _taken[cell] = Taken(cell, now) + (across - now) / CountSeconds;
        _counted[cell] = now;
    }

    /// <summary>Whether cars have to wait before it.</summary>
    public bool Held(int cell) => Now < _until[cell] && (Now - _since[cell]) % (Walks + Drives) < Walks;

    /// <summary>Whether somebody who takes so many seconds gets across before the cars have their turn.</summary>
    public bool Lets(int cell, double seconds) => Held(cell) && (Now - _since[cell]) % (Walks + Drives) + seconds <= Walks;

    /// <summary>The share of the time cars get through, reckoned from those who have lately crossed.</summary>
    public double Open(int cell, double now) => _taken[cell] == 0 ? 1 : Math.Max(Drives / (Walks + Drives), Math.Exp(-Taken(cell, now)));

    /// <summary>Seconds a car is held up there on average.</summary>
    public double Wait(int cell, double now) => (1 - Open(cell, now)) * Waits;

    private double Taken(int cell, double now) => _taken[cell] == 0 ? 0 : _taken[cell] * Math.Exp((_counted[cell] - now) / CountSeconds);
}
