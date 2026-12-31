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
    public (float Commute, float Health, float Leisure, float Work) HappinessParts => _mood.Parts;

    /// <inheritdoc cref="CityMood.TooManyCut"/>
    public bool TooManyCut => _mood.TooManyCut;

    private float ShareCut()
    {
        int residents = 0, staff = 0, dark = 0, idle = 0;
        foreach (var b in Buildings)
        {
            if (b is not { Kind: BuildingKind.Zoned, Abandoned: false }) continue;
            var cut = b.HasUtilities ? 0 : b.Occupants;
            if (b.Zone == ZoneType.Residential) (residents, dark) = (residents + b.Occupants, dark + cut);
            else (staff, idle) = (staff + b.Occupants, idle + cut);
        }
        return Math.Max(dark / (float)Math.Max(1, residents), idle / (float)Math.Max(1, staff));
    }

    /// <summary>Every home in the order of their numbers, derelict ones too.</summary>
    private IEnumerable<(HappinessState Home, int People)> HomesByNumber =>
        Buildings.Where(b => b is { Zone: ZoneType.Residential }).Select(b => (b!.Happiness, b.Occupants));

    private float[] _atWork = [];

    /// <summary>Before the day's counts are cleared.</summary>
    private void CloseHappiness(Building home) =>
        _mood.Count(home.Happiness, new(Happiness.FeltCommute(home.CommuteYesterday, home.CommuteCountToday, home.IdleToday), home.Health, home.Leisure, _atWork[home.Id]), home.Occupants, _parkTonight is { } park && LivesBeside(park, home) ? Happiness.FromCentralPark : 0);

    /// <summary>A save keeps how happy a home was, but not the day behind it: that is read off how its people live now.</summary>
    private void RestoreHappyDays()
    {
        Life.ShareAtWork(ref _atWork);
        foreach (var b in Buildings)
            if (b is { Zone: ZoneType.Residential, Happiness.Value: >= 0 }) b.Happiness.Day = new(b.CommuteYesterday, b.Health, b.Leisure, _atWork[b.Id]);
    }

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
        Parts = [m.Parts.Commute, m.Parts.Health, m.Parts.Leisure, m.Parts.Work],
        Cells = m.Cells, Since = m.Since, Turns = m.Turns,
        Usual = [m.Usual.Commute, m.Usual.Health, m.Usual.Leisure, m.Usual.AtWork], Loss = ProtestLossYesterday, Cut = m.Cut,
    };

    /// <summary>Only once the roads and the bus lines are there.</summary>
    private void RestoreMood(SaveGame.MoodData d)
    {
        ProtestLossYesterday = d.Loss;
        // saves from before work counted have power and water in its place, or nothing
        _mood.Restore(new(d.Now, d.Before,
            d.Parts is [var commute, var health, var leisure, var work] ? (commute, health, leisure, work) : default,
            d.Cells is null ? null : [.. d.Cells.Where(c => c is >= 0 and < Grid.CellCount && Roads.Lanes[c] > 0)], d.Since, d.Turns,
            d.Usual is [var usual, var healthy, var rested, .. var atWork] ? new(usual, healthy, rested, atWork is [var share] ? share : 1) : default, d.Cut));
        if (ProtestNow is not { } now) return;
        Traffic.SetClosed(now.Cells);
        Transit.Buses.RoadsClosed(Clock.PhysicsSeconds);
    }
}
