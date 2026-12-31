namespace OpenCity.Sim;

/// <summary>People who stand on a stretch of road until the city is happier.</summary>
/// <param name="Cells">The road they hold, from one end to the other.</param>
public sealed record Protest(int[] Cells, int SinceDay);

/// <summary>What six in the morning brings.</summary>
public enum ProtestTurn : byte
{
    Stays,
    /// <summary>Everybody goes home.</summary>
    Ends,
    /// <summary>People take to a street, or to another one; see <see cref="ProtestStreet"/>.</summary>
    Gathers,
}

/// <summary>A <see cref="CityMood"/> as it is kept.</summary>
/// <param name="Turns">A protest begins or ends the coming morning.</param>
/// <param name="Usual">How the average home lived before the protest.</param>
/// <param name="Cut">As <see cref="CityMood.Cut"/>.</param>
public readonly record struct SavedMood(float? Now, float? Before, (float Commute, float Health, float Leisure, float Work) Parts,
    int[]? Cells, int Since, bool Turns, Wellbeing Usual, float Cut = 0);

/// <summary>How happy the city is, and whether its people take to the streets. It says what they do; closing the road is up to others.</summary>
public sealed class CityMood
{
    /// <summary>When protests begin and end, in minutes of the day.</summary>
    public const int TurnsAt = 6 * 60;

    /// <summary>Average happiness of the residents at the last midnight; null when no home has been reckoned.</summary>
    public float? Now { get; set; }
    /// <summary>The same a day earlier.</summary>
    public float? Before { get; private set; }
    /// <summary>What each part of happiness came to on average, 0..1.</summary>
    public (float Commute, float Health, float Leisure, float Work) Parts { get; private set; }
    /// <summary>The share of the residents, or of the staff if that is larger, without power or water at the last midnight. To be set before the homes are counted.</summary>
    public float Cut { get; set; }
    /// <summary>Whether that alone keeps people on the streets.</summary>
    public bool TooManyCut => Cut >= Happiness.TooManyCut;
    /// <summary>The protest under way, or null. The same object for as long as nothing about it changes.</summary>
    public Protest? Protest { get; private set; }

    /// <summary>What the homes come to while midnight goes through them.</summary>
    private (double People, double Happy, double Commute, double Health, double Leisure, double Work) _sum;
    /// <summary>Midnight decided that a protest begins this morning, or that the one under way ends.</summary>
    private bool _turns;
    /// <summary>How the city lived on average before the protest, for homes that are newer.</summary>
    private Wellbeing _usual;

    /// <summary>Midnight: reckons one home. The order of the homes shows in the last digits of the average.</summary>
    /// <param name="extra">See <see cref="Happiness.FromCentralPark"/>.</param>
    public void Count(HappinessState home, in Wellbeing day, int people, float extra = 0)
    {
        if (people == 0)
        {
            home.Value = -1;
            return;
        }
        home.Day = day;
        // what an outage does to them is not the closed road's doing
        var felt = Protest is null || TooManyCut ? day : Happiness.Better(home.Before ??= _usual, day);
        home.Value = Happiness.Of(felt, extra);
        _sum = (_sum.People + people, _sum.Happy + people * home.Value, _sum.Commute + people * Happiness.CommuteMark(felt.Commute),
            _sum.Health + people * felt.Health, _sum.Leisure + people * felt.Leisure, _sum.Work + people * Happiness.WorkMark(felt.AtWork));
    }

    /// <summary>Midnight, once every home is counted.</summary>
    public void CloseDay()
    {
        Before = Now;
        var m = _sum;
        _sum = default;
        Now = m.People > 0 ? (float)(m.Happy / m.People) : null;
        Parts = m.People > 0 ? ((float)(m.Commute / m.People), (float)(m.Health / m.People), (float)(m.Leisure / m.People), (float)(m.Work / m.People)) : default;
    }

    /// <summary>Midnight: whether the coming morning changes anything.</summary>
    /// <param name="homes">All of them in the order of their numbers, derelict ones too.</param>
    public void Decide(int population, IEnumerable<(HappinessState Home, int People)> homes)
    {
        _turns = Protest is null ? (Now < Happiness.StartsBelow || TooManyCut) && population >= Happiness.LeastPeople : Now is null || Now >= Happiness.EndsAt && !TooManyCut;
        if (Protest is not null) return;
        if (_turns) RememberUsual(homes);
        else ForgetUsual(homes);
    }

    /// <summary>What happens at <see cref="TurnsAt"/>. Unless everything stays, <see cref="Hold"/> is to follow.</summary>
    public ProtestTurn Morning(RoadNetwork roads)
    {
        var turns = _turns;
        _turns = false;
        if (Protest is not { } now) return turns ? ProtestTurn.Gathers : ProtestTurn.Stays;
        if (turns) return ProtestTurn.Ends;
        // the player has torn up or rebuilt the road they stood on
        return Stretches.Of(roads).Exists(s => s.Length == now.Cells.Length && s.All(now.Cells.Contains)) ? ProtestTurn.Stays : ProtestTurn.Gathers;
    }

    /// <summary>Has the people stand on these cells and nowhere else; null sends them home.</summary>
    /// <param name="homes">As for <see cref="Decide"/>.</param>
    public void Hold(int[]? cells, int today, IEnumerable<(HappinessState Home, int People)> homes)
    {
        Protest = cells is null ? null : new(cells, Protest?.SinceDay ?? today);
        if (cells is null) ForgetUsual(homes);
    }

    /// <summary>Roads changed: people leave what is no longer a stretch of street.</summary>
    /// <returns>The cells they left.</returns>
    public int[] LeaveLostRoads(RoadNetwork roads)
    {
        if (Protest is not { } now) return [];
        var left = Array.FindAll(now.Cells, Stands);
        if (left.Length == now.Cells.Length) return [];
        Protest = now with { Cells = left };
        return Array.FindAll(now.Cells, c => !Stands(c));

        bool Stands(int c) => roads.Lanes[c] > 0 && !roads.IsIntersection(c) && !roads.IsRing(c);
    }

    /// <summary>Null when there is nothing to keep.</summary>
    public SavedMood? Capture() => Now is null && Protest is null ? null : new(Now, Before, Parts, Protest?.Cells, Protest?.SinceDay ?? 0, _turns, _usual, Cut);

    public void Restore(in SavedMood saved)
    {
        (Now, Before, Parts, _turns, _usual, Cut) = (saved.Now, saved.Before, saved.Parts, saved.Turns, saved.Usual, saved.Cut);
        Protest = saved.Cells is null ? null : new(saved.Cells, saved.Since);
    }

    /// <summary>Keeps how every home lived yesterday, for as long as the protest lasts.</summary>
    private void RememberUsual(IEnumerable<(HappinessState Home, int People)> homes)
    {
        double people = 0, commute = 0, health = 0, leisure = 0, work = 0;
        foreach (var (home, n) in homes)
        {
            home.Before = home.Value >= 0 ? home.Day : null;
            if (home.Before is not { } day) continue;
            (people, commute) = (people + n, commute + n * day.Commute);
            (health, leisure, work) = (health + n * day.Health, leisure + n * day.Leisure, work + n * day.AtWork);
        }
        _usual = people > 0 ? new((float)(commute / people), (float)(health / people), (float)(leisure / people), (float)(work / people)) : default;
    }

    private void ForgetUsual(IEnumerable<(HappinessState Home, int People)> homes)
    {
        foreach (var (home, _) in homes) home.Before = null;
        _usual = default;
    }
}
