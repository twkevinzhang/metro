namespace OpenCity.Sim;

/// <summary>What a save keeps of the airport: people who landed today and yesterday, how they went on into town (by <see cref="ShopMode"/>), and whether the guests of the events there would rather fly.</summary>
public sealed record SavedAirport(int Landed, int LandedYesterday, int[] Ways, int[] WaysYesterday, bool GuestsFly);

/// <summary>The day at the airport: how many have landed, and how they got into town.</summary>
public sealed class Airport
{
    public int Landed { get; private set; }
    public int LandedYesterday { get; private set; }
    /// <summary>How those who got to where they were going went there, by <see cref="ShopMode"/>.</summary>
    public int[] Ways { get; private set; } = new int[4];
    public int[] WaysYesterday { get; private set; } = new int[4];
    /// <summary>Whether it was quicker and cheaper for the guests of events to fly, when that was last looked at: then they come before the shoppers.</summary>
    public bool GuestsFly { get; set; }

    public void Lands() => Landed++;

    public void WentBy(ShopMode way) => Ways[(int)way]++;

    public void CloseDay()
    {
        (LandedYesterday, Landed) = (Landed, 0);
        (Ways, WaysYesterday) = (WaysYesterday, Ways);
        Array.Clear(Ways);
    }

    public SavedAirport Capture() => new(Landed, LandedYesterday, [.. Ways], [.. WaysYesterday], GuestsFly);

    public void Restore(SavedAirport d)
    {
        (Landed, LandedYesterday, GuestsFly) = (d.Landed, d.LandedYesterday, d.GuestsFly);
        if (d.Ways.Length == 4) Ways = [.. d.Ways];
        if (d.WaysYesterday.Length == 4) WaysYesterday = [.. d.WaysYesterday];
    }
}
