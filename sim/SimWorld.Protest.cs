namespace OpenCity.Sim;

/// <summary>How happy the city is, and the road its people close when they have had enough. When and where they do is up to <see cref="CityMood"/> and <see cref="ProtestStreet"/>.</summary>
public sealed partial class SimWorld
{
    private readonly CityMood _mood = new();

    /// <inheritdoc cref="CityMood.Now"/>
    public float? CityHappiness { get => _mood.Now; internal set => _mood.Now = value; }
    /// <inheritdoc cref="CityMood.Before"/>
    public float? CityHappinessBefore => _mood.Before;
    /// <inheritdoc cref="CityMood.Parts"/>
    public (float Commute, float Health, float Leisure, float Utilities) HappinessParts => _mood.Parts;

    /// <summary>Every home in the order of their numbers, derelict ones too.</summary>
    private IEnumerable<(HappinessState Home, int People)> HomesByNumber =>
        Buildings.Where(b => b is { Zone: ZoneType.Residential }).Select(b => (b!.Happiness, b.Occupants));

    private void CloseHappiness(Building home) =>
        _mood.Count(home.Happiness, new(home.CommuteYesterday, home.Health, home.Leisure, home.HasUtilities), home.Occupants);

    private void HappinessDaily()
    {
        _mood.CloseDay();
        DecideProtest();
    }

    // ---- the protest ----

    /// <inheritdoc cref="CityMood.TurnsAt"/>
    internal const int ProtestAt = CityMood.TurnsAt;

    /// <inheritdoc cref="CityMood.Protest"/>
    public Protest? ProtestNow => _mood.Protest;
    /// <summary>Tax the buildings along a closed road did not pay over the last full day.</summary>
    public long ProtestLossYesterday { get; private set; }

    /// <summary>Whether people stand on the road at every door of a building: then it pays no tax.</summary>
    public bool InProtest(Building b) => ProtestNow is not null && b.Doors.Length > 0 && Array.TrueForAll(b.Doors, d => Roads.Closed[d.Cell]);

    internal void DecideProtest() => _mood.Decide(Population, HomesByNumber);

    internal void ProtestMinute(int minute)
    {
        if (minute != ProtestAt) return;
        switch (_mood.Morning(Roads))
        {
            case ProtestTurn.Ends: Hold(null); break;
            case ProtestTurn.Gathers: Hold(RichestStretch()); break;
        }
    }

    /// <summary>Has the people stand on these cells and nowhere else; null sends them home.</summary>
    internal void Hold(int[]? cells)
    {
        _mood.Hold(cells, Clock.Day, HomesByNumber);
        Traffic.SetClosed(cells ?? [], cells is null ? null : DoorsShut(cells));
        Transit.Buses.RoadsClosed(Clock.PhysicsSeconds);
        CityVersion++;
    }

    /// <summary>Roads changed: what is no longer a stretch of street is open. Before anybody finds their way anew.</summary>
    /// <returns>Whether anything was opened.</returns>
    private bool LeaveLostRoads()
    {
        var lost = _mood.LeaveLostRoads(Roads);
        foreach (var c in lost) Roads.Closed[c] = false;
        return lost.Length > 0;
    }

    internal int[]? RichestStretch() =>
        ProtestStreet.Pick(Roads, Gates, Water, [.. Buildings.Where(b => b is { AccessCell: >= 0 }).Select(b => (b!.Doors, b.TaxPaid))]);

    internal SaveGame.MoodData? CaptureMood() => _mood.Capture() is not { } m ? null : new()
    {
        Now = m.Now, Before = m.Before,
        Parts = [m.Parts.Commute, m.Parts.Health, m.Parts.Leisure, m.Parts.Utilities],
        Cells = m.Cells, Since = m.Since, Turns = m.Turns,
        Usual = [m.Usual.Commute, m.Usual.Health, m.Usual.Leisure], Loss = ProtestLossYesterday,
    };

    /// <summary>Only once the roads and the bus lines are there.</summary>
    private void RestoreMood(SaveGame.MoodData d)
    {
        ProtestLossYesterday = d.Loss;
        _mood.Restore(new(d.Now, d.Before,
            d.Parts is [var commute, var health, var leisure, var utilities] ? (commute, health, leisure, utilities) : default,
            d.Cells is null ? null : [.. d.Cells.Where(c => c is >= 0 and < Grid.CellCount && Roads.Lanes[c] > 0)], d.Since, d.Turns,
            d.Usual is [var usual, var healthy, var rested] ? new(usual, healthy, rested, true) : default));
        if (ProtestNow is not { } now) return;
        Traffic.SetClosed(now.Cells);
        Transit.Buses.RoadsClosed(Clock.PhysicsSeconds);
    }
}
