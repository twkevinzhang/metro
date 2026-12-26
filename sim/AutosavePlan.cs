namespace OpenCity.Sim;

/// <summary>When the game saves by itself: at midnight, when the streets are empty, and before the city is left.</summary>
/// <param name="gap">Seconds from one save at midnight to the next: at the fast speeds a day is soon over.</param>
public sealed class AutosavePlan(double gap = AutosavePlan.Gap)
{
    public const double Gap = 5 * 60;
    /// <summary>A city only looked at for less than this has nothing worth keeping.</summary>
    public const int GlanceTicks = 60 * SimClock.TicksPerGameMinute;
    private const long TicksPerDay = 24 * 60 * SimClock.TicksPerGameMinute;

    private long _tick, _orders, _day;
    private double _at;
    private bool _bare;

    /// <summary>Another city is played from now on.</summary>
    /// <param name="orders">How many orders the player has given so far, in all.</param>
    /// <param name="bare">It is an empty map, which is nothing until something is built on it.</param>
    public void Begin(long tick, long orders, double now, bool bare)
    {
        Saved(tick, orders);
        (_day, _at, _bare) = (tick / TicksPerDay, now, bare);
    }

    /// <summary>The city as it is now has been saved, by whomever.</summary>
    public void Saved(long tick, long orders) => (_tick, _orders, _bare) = (tick, orders, _bare && orders == _orders);

    /// <summary>Whether to save now, asked all the time: once after a midnight, unless the last such save was only just made.</summary>
    public bool Midnight(long tick, long orders, double now)
    {
        var day = tick / TicksPerDay;
        if (day == _day) return false;
        _day = day;
        if (now - _at < gap || _bare && orders == _orders) return false;
        _at = now;
        return true;
    }

    /// <summary>Whether anything would be lost if the city were left now.</summary>
    public bool Leaving(long tick, long orders) => orders != _orders || !_bare && tick - _tick >= GlanceTicks;
}
