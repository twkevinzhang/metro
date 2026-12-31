namespace OpenCity.Sim;

/// <summary>What a save keeps of the freight station: lorries out of town and into it, today and yesterday, and the loads that left by it today.</summary>
public sealed record SavedRail(int Out, int In, int OutYesterday, int InYesterday, int Exports);

/// <summary>
/// The day at the freight station: which lorries have a place there. One takes it as it sets out, and gives it back if it never gets there.
/// Where they go and what they carry is up to others.
/// </summary>
public sealed class Railhead(SimClock clock)
{
    /// <summary>Lorries on the road with a place, by the number of their owner.</summary>
    private readonly Dictionary<int, (int Day, bool Inbound)> _lorries = [];

    /// <summary>Places taken today by lorries that bring goods to the station, and by those that take goods into town from there.</summary>
    public int Out { get; private set; }
    public int In { get; private set; }
    /// <summary>Yesterday: loads that left town here, and lorries that set out into town.</summary>
    public int OutYesterday { get; private set; }
    public int InYesterday { get; private set; }
    /// <summary>Loads that left town here since midnight.</summary>
    public int Exports { get; private set; }

    public int Taken => Out + In;
    public bool TakesOut => Taken < PortSpecs.Lorries;
    public bool TakesIn => TakesOut && In < PortSpecs.LorriesIn;

    /// <summary>A lorry is about to set out. Has to be told before it does: it may be there at once.</summary>
    public void Leaves(int lorry, bool inbound)
    {
        _lorries[lorry] = (clock.Day, inbound);
        if (inbound) In++;
        else Out++;
    }

    /// <summary>Any lorry has ended its trip, or was called off; those that have no place here are nobody's business.</summary>
    public void Ended(int lorry, bool failed)
    {
        if (!_lorries.Remove(lorry, out var was)) return;
        if (!failed)
        {
            if (!was.Inbound) Exports++;
        }
        else if (was.Day != clock.Day) return;
        else if (was.Inbound) In--;
        else Out--;
    }

    /// <summary>Midnight: all places are free again.</summary>
    /// <returns>How many loads left town here.</returns>
    public int CloseDay()
    {
        var loads = Exports;
        (OutYesterday, InYesterday, Out, In, Exports) = (loads, In, 0, 0, 0);
        return loads;
    }

    /// <summary>Lorries on the road are not saved, and so do not hold a place either.</summary>
    public SavedRail Capture()
    {
        int Going(bool inbound) => _lorries.Values.Count(l => l.Inbound == inbound && l.Day == clock.Day);
        return new(Out - Going(false), In - Going(true), OutYesterday, InYesterday, Exports);
    }

    public void Restore(SavedRail d) => (Out, In, OutYesterday, InYesterday, Exports) = (d.Out, d.In, d.OutYesterday, d.InYesterday, d.Exports);
}
