namespace OpenCity.Sim;

/// <summary>People who stand on a stretch of road until the city is happier.</summary>
/// <param name="Cells">The road they hold, from one end to the other.</param>
public sealed record Protest(int[] Cells, int SinceDay);

/// <summary>How happy the city is, and what its people do about it.</summary>
public sealed partial class SimWorld
{
    /// <summary>Average happiness of the residents at the last midnight; null when no home has been reckoned.</summary>
    public float? CityHappiness { get; internal set; }
    /// <summary>The same a day earlier.</summary>
    public float? CityHappinessBefore { get; private set; }
    /// <summary>What each part of happiness came to on average, 0..1.</summary>
    public (float Commute, float Health, float Leisure, float Utilities) HappinessParts { get; private set; }

    /// <summary>What the homes come to while midnight goes through them.</summary>
    private (double People, double Happy, double Commute, double Health, double Leisure, double Utilities) _mood;

    private void CloseHappiness(Building home)
    {
        if (home.Occupants == 0)
        {
            home.Happiness.Value = -1;
            return;
        }
        var day = new Wellbeing(home.CommuteYesterday, home.Health, home.Leisure, home.HasUtilities);
        home.Happiness.Day = day;
        if (ProtestNow is not null) day = Happiness.Better(home.Happiness.Before ??= _usual, day);
        home.Happiness.Value = Happiness.Of(day);
        var n = home.Occupants;
        _mood = (_mood.People + n, _mood.Happy + n * home.Happiness.Value, _mood.Commute + n * Happiness.CommuteMark(day.Commute),
            _mood.Health + n * day.Health, _mood.Leisure + n * day.Leisure, _mood.Utilities + (day.Utilities ? n : 0));
    }

    private void HappinessDaily()
    {
        CityHappinessBefore = CityHappiness;
        var m = _mood;
        _mood = default;
        CityHappiness = m.People > 0 ? (float)(m.Happy / m.People) : null;
        HappinessParts = m.People > 0 ? ((float)(m.Commute / m.People), (float)(m.Health / m.People), (float)(m.Leisure / m.People), (float)(m.Utilities / m.People)) : default;
        DecideProtest();
    }

    // ---- the protest ----

    /// <summary>06:00, when protests begin and end.</summary>
    internal const int ProtestAt = 6 * 60;

    /// <summary>The protest under way, or null.</summary>
    public Protest? ProtestNow { get; private set; }
    /// <summary>Tax the buildings along a closed road did not pay over the last full day.</summary>
    public long ProtestLossYesterday { get; private set; }
    /// <summary>Midnight decided that a protest begins this morning, or that the one under way ends.</summary>
    private bool _protestTurns;
    /// <summary>How the city lived on average before the protest, for homes that are newer.</summary>
    private Wellbeing _usual;

    /// <summary>Whether people stand on the road at every door of a building: then it pays no tax.</summary>
    public bool InProtest(Building b) => ProtestNow is not null && b.Doors.Length > 0 && Array.TrueForAll(b.Doors, d => Roads.Closed[d.Cell]);

    /// <summary>Midnight: whether the coming morning changes anything.</summary>
    internal void DecideProtest()
    {
        _protestTurns = ProtestNow is null ? CityHappiness < Happiness.StartsBelow && Population >= Happiness.LeastPeople : CityHappiness is null or >= Happiness.EndsAt;
        if (ProtestNow is null) RememberUsual(_protestTurns);
    }

    /// <summary>Keeps how every home lived yesterday, for as long as the protest lasts, or forgets it.</summary>
    private void RememberUsual(bool keep)
    {
        double people = 0, commute = 0, health = 0, leisure = 0;
        foreach (var b in Buildings)
        {
            if (b is not { Zone: ZoneType.Residential }) continue;
            b.Happiness.Before = keep && b.Happiness.Value >= 0 ? b.Happiness.Day : null;
            if (b.Happiness.Before is not { } day) continue;
            (people, commute) = (people + b.Occupants, commute + b.Occupants * day.Commute);
            (health, leisure) = (health + b.Occupants * day.Health, leisure + b.Occupants * day.Leisure);
        }
        _usual = people > 0 ? new((float)(commute / people), (float)(health / people), (float)(leisure / people), true) : default;
    }

    internal void ProtestMinute(int minute)
    {
        if (minute != ProtestAt) return;
        var turns = _protestTurns;
        _protestTurns = false;
        if (ProtestNow is { } now)
        {
            if (turns) Hold(null);
            // the player has torn up or rebuilt the road they stood on
            else if (!Stretches.Of(Roads).Exists(s => s.Length == now.Cells.Length && s.All(now.Cells.Contains))) Hold(RichestStretch());
        }
        else if (turns) Hold(RichestStretch());
    }

    /// <summary>Has the people stand on these cells and nowhere else; null sends them home.</summary>
    internal void Hold(int[]? cells)
    {
        ProtestNow = cells is null ? null : new(cells, ProtestNow?.SinceDay ?? Clock.Day);
        if (cells is null) RememberUsual(false);
        Traffic.SetClosed(cells ?? [], cells is null ? null : DoorsShut(cells));
        Transit.Buses.RoadsClosed(Clock.PhysicsSeconds);
        CityVersion++;
    }

    /// <summary>Roads changed: what is no longer a stretch of street is open. Before anybody finds their way anew.</summary>
    /// <returns>Whether anything was opened.</returns>
    private bool LeaveLostRoads()
    {
        if (ProtestNow is not { } now) return false;
        var left = Array.FindAll(now.Cells, c => Roads.Lanes[c] > 0 && !Roads.IsIntersection(c) && !Roads.IsRing(c));
        if (left.Length == now.Cells.Length) return false;
        foreach (var c in now.Cells) Roads.Closed[c] = false;
        foreach (var c in left) Roads.Closed[c] = true;
        ProtestNow = now with { Cells = left };
        return true;
    }

    internal SaveGame.MoodData? CaptureMood() => CityHappiness is null && ProtestNow is null ? null : new()
    {
        Now = CityHappiness, Before = CityHappinessBefore,
        Parts = [HappinessParts.Commute, HappinessParts.Health, HappinessParts.Leisure, HappinessParts.Utilities],
        Cells = ProtestNow?.Cells, Since = ProtestNow?.SinceDay ?? 0, Turns = _protestTurns,
        Usual = [_usual.Commute, _usual.Health, _usual.Leisure], Loss = ProtestLossYesterday,
    };

    /// <summary>Only once the roads and the bus lines are there.</summary>
    private void RestoreMood(SaveGame.MoodData d)
    {
        (CityHappiness, CityHappinessBefore, _protestTurns, ProtestLossYesterday) = (d.Now, d.Before, d.Turns, d.Loss);
        if (d.Parts is [var commute, var health, var leisure, var utilities]) HappinessParts = (commute, health, leisure, utilities);
        if (d.Usual is [var usual, var healthy, var rested]) _usual = new(usual, healthy, rested, true);
        if (d.Cells is null) return;
        ProtestNow = new([.. d.Cells.Where(c => c is >= 0 and < Grid.CellCount && Roads.Lanes[c] > 0)], d.Since);
        Traffic.SetClosed(ProtestNow.Cells);
        Transit.Buses.RoadsClosed(Clock.PhysicsSeconds);
    }

    /// <summary>
    /// The stretch of street whose buildings paid the most tax yesterday, of those that cut nobody else off from the world outside;
    /// if they all do, the one that cuts off the fewest. Null when nobody pays any.
    /// </summary>
    internal int[]? RichestStretch()
    {
        var tax = new long[Grid.CellCount];
        foreach (var b in Buildings)
            if (b is { AccessCell: >= 0 and < Grid.CellCount }) tax[b.AccessCell] += b.TaxPaid;
        var none = new bool[RoadNetwork.NodeCount];
        var linked = Linked(none);
        int[]? best = null;
        var fewest = int.MaxValue;
        foreach (var (cells, _) in Stretches.Of(Roads).Where(s => !s.Any(Unfit)).Select(s => (Cells: s, Tax: s.Sum(c => tax[c]))).Where(s => s.Tax > 0)
                     .OrderByDescending(s => s.Tax).ThenBy(s => s.Cells.Min()))
        {
            var shut = new bool[RoadNetwork.NodeCount];
            foreach (var c in cells) shut[c] = true;
            var still = Linked(shut);
            var lost = Buildings.Count(b => b is not null && Array.Exists(b.Doors, d => !shut[d.Cell]) && Array.Exists(b.Doors, d => linked(d.Cell)) && !Array.Exists(b.Doors, d => still(d.Cell)));
            if (lost >= fewest) continue;
            (best, fewest) = (cells, lost);
            if (lost == 0) break;
        }
        return best;

        bool Unfit(int cell) => Water[cell] || Roads.IsBeside(cell) || Roads.IsRamp(cell) || Roads.Interchanges.Any(i => i.Covers(Grid.FromIndex(cell)));

        // whether one gets there from outside, and out again
        Func<int, bool> Linked(bool[] shut)
        {
            bool[] inward = Stretches.Reached(Roads, Gates, shut, back: false), outward = Stretches.Reached(Roads, Gates, shut, back: true);
            return cell => inward[cell] && outward[cell];
        }
    }
}
